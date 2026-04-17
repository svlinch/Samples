using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using VContainer;

public class CommandFlushWorker
{
    [Inject] private readonly IUserContext _context;
    [Inject] private readonly IServerService _server;

    private bool _isProcessing;
    public bool IsProcessing => _isProcessing;

    public async UniTask<bool> FlushBatchAsync(CancellationToken cts)
    {
        var batch = _context.LocalQueue.PeekBatch(20);
        if (batch.Count == 0) return true;

        _isProcessing = true;
        
        var locks = new List<IDisposable>();
        try
        {
            var entityPairs = batch.Select(op => (op.EntityType, op.EntityId)).Distinct().ToList();
            foreach (var (type, id) in entityPairs)
            {
                var inbox = GetInbox(id, type);
                locks.Add(inbox.AcquireNetworkLock());
            }

            UnityEngine.Debug.Log(" sending flush :" + batch.Count);
            var response = await _server.ApplyOpsBatch(batch, cts);

            if (response.Success && response.Results.Count == batch.Count)
            {
                UnityEngine.Debug.Log(" flush success");
                ConfirmCommands(batch, response);
                return true;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            UnityEngine.Debug.Log(" flush rejected :" + ex);
        }
        finally
        {
            UnityEngine.Debug.Log(" finally ?");
            _isProcessing = false;
            foreach (var l in locks) l.Dispose();
            locks.Clear();
        }
        return false;
    }

    private void ConfirmCommands(List<IPlayerOp> batch, FlushResponse response)
    {
        var inboxes = new Dictionary<string, IEntityInbox>();
        for(var i = 0; i < batch.Count; i++)
        {
            if (batch[i] != null)
            {
                batch[i].IsConfirmed = true;
                batch[i].GSI = response.Results[i];

                if (inboxes.TryGetValue(batch[i].EntityId, out var inbox))
                {
                    inbox.AddConfirmed(batch[i]);
                }
                else
                {
                    inboxes[batch[i].EntityId] = GetInbox(batch[i].EntityId, batch[i].EntityType);
                    inboxes[batch[i].EntityId].AddConfirmed(batch[i]);
                }
            }
        }
        inboxes.Clear();
    }

    private IEntityInbox GetInbox(string id, EntityType type)
    {
        return _context.GetEntitySet(type).GetOrCreate(id).Inbox;
    }
}

public class FlushResponse
{
    public bool Success { get; set; }
    public List<long> Results { get; set; }
}