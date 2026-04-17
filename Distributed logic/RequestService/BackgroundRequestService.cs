using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;
using VContainer;

public interface IBackgroundRequest
{
    int MaxRetries { get; }
    int RetryCount { get; set; }
    string EntityId { get; set; }
    UniTask<bool> ExecuteAsync(CancellationToken token);
}

public interface IBackgroundRequestService : IDisposable
{
    void Enqueue<TRequest>(Action<TRequest> initialize, string entityId, string channel = "default") where TRequest : IBackgroundRequest;
    void HandleUpdate(float dt);
    bool IsBusy(string entityId);
}

public class BackgroundRequestService : IBackgroundRequestService
{
    [Inject] private readonly IObjectResolver _resolver;

    private class RequestEntry
    {
        public IBackgroundRequest Request;
        public float NextTryTime;
        public string Channel;
    }

    private readonly List<RequestEntry> _activeRequests = new(); 
    private readonly HashSet<(Type, string)> _scheduledTasks = new();

    private readonly CancellationTokenSource _cts = new();

    public bool IsBusy(string entityId) => _activeRequests.Any(r => r.Request.EntityId == entityId);

    public void Enqueue<TRequest>(Action<TRequest> initialize, string entityId, string channel = "default") where TRequest : IBackgroundRequest
    {
        var key = (typeof(TRequest), entityId);

        if (_scheduledTasks.Contains(key)) return;

        var request = _resolver.Resolve<TRequest>();
        initialize?.Invoke(request);

        _scheduledTasks.Add(key);
        _activeRequests.Add(new RequestEntry
        {
            Request = request,
            Channel = channel
        });
    }

    public void HandleUpdate(float dt)
    {
        for (int i = _activeRequests.Count - 1; i >= 0; i--)
        {
            var entry = _activeRequests[i];

            if (IsChannelBusy(entry.Channel, entry)) continue;

            if (Time.time < entry.NextTryTime) continue;

            ProcessRequest(entry).Forget();
        }
    }

    private async UniTaskVoid ProcessRequest(RequestEntry entry)
    {
        entry.NextTryTime = float.MaxValue;

        bool success = await ExecuteWithSafety(entry.Request);

        if (success || entry.Request.RetryCount >= entry.Request.MaxRetries)
        {
            var key = (entry.Request.GetType(), entry.Request.EntityId);
            _scheduledTasks.Remove(key);
            _activeRequests.Remove(entry);
        }
        else
        {
            entry.Request.RetryCount++;
            var delay = Mathf.Pow(2, entry.Request.RetryCount);
            entry.NextTryTime = Time.time + delay;
        }
    }

    private bool IsChannelBusy(string channel, RequestEntry current)
    {
        int index = _activeRequests.IndexOf(current);
        for (int i = 0; i < index; i++)
        {
            if (_activeRequests[i].Channel == channel) return true;
        }
        return false;
    }

    private async UniTask<bool> ExecuteWithSafety(IBackgroundRequest request)
    {
        try
        {
            Debug.Log(request.ToString());
            return await request.ExecuteAsync(_cts.Token);
        }
        catch (OperationCanceledException) 
        { 
            return false;
        }
        catch (Exception e)
        {
            Debug.LogError($"[RequestService] Critical error in {request.GetType().Name}: {e.Message}");
            return false;
        }
    }

    public void Dispose()
    {
        if (_cts.IsCancellationRequested) return;
        _cts.Cancel();
        _cts.Dispose();
    }
}