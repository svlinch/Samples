using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class LocalCommandsQueue : IDisposable
{
    private readonly Queue<IPlayerOp> _queue = new();
    private readonly Dictionary<string, Dictionary<string, IPlayerOp>> _perEntity = new();
    private readonly Dictionary<string, IPlayerOp> _byOpId = new();

    private long _version;
    private long _lastSavedVersion;
    private float _lastSavedTime;

    public Queue<IPlayerOp> Queue => _queue;
    public int OpsCount => _queue.Count;
    public long Version => _version;
    public float LastSaveTime => _lastSavedTime;
    public bool IsDirty => _version != _lastSavedVersion;

    public event Action<IPlayerOp> OnNewOp;
    public void SetLastSaved(long version)
    {
        _lastSavedVersion = version;
        _lastSavedTime = Time.time;
    }

    public void RestoreFromDisk(List<IPlayerOp> ops)
    {
        _queue.Clear();
        _perEntity.Clear();
        _byOpId.Clear();

        foreach (var op in ops)
        {
            AddInternal(op);
        }

        var lastDsi = _queue.Count > 0 ? _queue.Last().DSI : 0;
        AppSession.InitializeDsi(lastDsi);

        _version++;
        _lastSavedVersion = _version;
    }

    public void Enqueue(IPlayerOp op)
    {
        _version++;

        op.SessionId = AppSession.Id;
        op.DSI = AppSession.NextDsi();

        // local-only ops are effectively confirmed immediately
        if (op.IsLocalOnly)
            op.IsConfirmed = true;

        AddInternal(op);
    }


    public List<IPlayerOp> GetConfirmedForEntity(string entityId)
    {
        if (!_perEntity.TryGetValue(entityId, out var dict))
            return new List<IPlayerOp>(0);

        return dict.Values
                   .Where(op => op.IsConfirmed)
                   .OrderBy(op => op.DSI)
                   .ToList();
    }


    public void CleanupConfirmedUpTo(string entityId, long maxDsi)
    {
        _version++;

        if (maxDsi <= 0)
            return;

        var newQueue = new Queue<IPlayerOp>(_queue.Count);

        while (_queue.Count > 0)
        {
            var op = _queue.Dequeue();

            if (op.EntityId == entityId &&
                op.DSI <= maxDsi)
            {
                RemoveInternal(op);
                continue;
            }

            newQueue.Enqueue(op);
        }

        while (newQueue.Count > 0)
            _queue.Enqueue(newQueue.Dequeue());
    }


    public List<IPlayerOp> PeekBatch(int maxCount)
    {
        if (_queue.Count == 0)
            return new List<IPlayerOp>(0);

        return _queue
            .Where(op => !op.IsLocalOnly && !op.IsConfirmed)
            .Take(maxCount)
            .ToList();
    }


    public IPlayerOp Find(string opId)
    {
        return _byOpId.TryGetValue(opId, out var op)
            ? op
            : null;
    }


    public IEnumerable<IPlayerOp> GetOpsForEntity(string entityId)
    {
        return _perEntity.TryGetValue(entityId, out var dict)
            ? dict.Values.OrderBy(op => op.DSI)
            : Enumerable.Empty<IPlayerOp>();
    }


    private void AddInternal(IPlayerOp op)
    {
        _queue.Enqueue(op);
        _byOpId[op.OpId] = op;

        if (!_perEntity.TryGetValue(op.EntityId, out var entityDict))
        {
            entityDict = new Dictionary<string, IPlayerOp>();
            _perEntity[op.EntityId] = entityDict;
        }

        entityDict[op.OpId] = op;
        OnNewOp?.Invoke(op);
    }

    private void RemoveInternal(IPlayerOp op)
    {
        _byOpId.Remove(op.OpId);

        if (_perEntity.TryGetValue(op.EntityId, out var entityDict))
        {
            entityDict.Remove(op.OpId);

            if (entityDict.Count == 0)
                _perEntity.Remove(op.EntityId);
        }
    }
    public void Dispose()
    {

    }
}