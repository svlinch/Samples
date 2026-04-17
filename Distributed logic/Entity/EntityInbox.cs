using System;
using System.Collections.Generic;
using System.Linq;

public interface IEntityInbox<out T> : IEntityInbox
{
    T Snapshot { get; }
}

public interface IEntityInbox
{
    void AddConfirmed(IPlayerOp op);
    float SavePeriod { get; }
    float TimeSaved { get; }
    bool HasChanges { get; }
    bool ReadyToWrite { get; }
    long LCI { get; }
    long GSI { get; set; }
    long SavedDSI { get; }
    long SavedGSI { get; }
    void Clear(long savedGSI);
    void ApplyResponce(ISyncResponse responce);
    IReadOnlyCollection<IPlayerOp> GetPendingOps();
    IDisposable AcquireNetworkLock();
    bool IsAcquired { get; }
    event Action<IPlayerOp> NewCommandAdded;
}

public class EntityInbox<T> : IEntityInbox<T> where T : class, ISequenceIndexed, IDeepCloneable<T>
{
    private readonly SortedDictionary<long, IPlayerOp> _buffer = new();
    private readonly Queue<IPlayerOp> _contiguous = new();

    private T _confirmedSnapshot;

    private int _activeNetworkRequests;

    private long _savedDSI;             
    private long _savedGSI;           
    private long _lastContiguousIndex;

    private long _lastServerIndex;

    private float _savePeriod;

    public float SavePeriod => _savePeriod;
    public float TimeSaved { get; set; }
    public bool HasGap => _lastContiguousIndex < _lastServerIndex;
    public bool HasChanges => _confirmedSnapshot != null || _contiguous.Count > 0;
    public bool ReadyToWrite => !HasGap && !IsAcquired;
    public bool IsAcquired => _activeNetworkRequests > 0;

    public long GSI { get => _lastServerIndex; set => _lastServerIndex = value; }
    public long SavedDSI => _savedDSI;
    public long SavedGSI => _savedGSI;
    public T Snapshot => _confirmedSnapshot;
    public long LCI => _lastContiguousIndex;

    public IDisposable AcquireNetworkLock() => new NetworkLock(this);
    public IReadOnlyCollection<IPlayerOp> GetPendingOps() => _contiguous.ToArray();

    public event Action<IPlayerOp> NewCommandAdded;
    public EntityInbox(long local, long global, float savePeriod = 5.0f)
    {
        _savedDSI = local;
        _lastContiguousIndex = global;
        _savedGSI = global;
        _savePeriod = savePeriod;
    }

    //Flush puts here each confirmed op(only this session intents)
    public void AddConfirmed(IPlayerOp op)
    {
        if (op == null || op.GSI <= 0)
            return;

        _buffer[op.GSI] = op;

        if (op.GSI > _lastServerIndex)
            _lastServerIndex = op.GSI;

        AdvanceContiguous();
    }

    //Server sync response. Can contain snapshot and pending ops(can contain both).
    public void ApplyResponce(ISyncResponse response)
    {
        if (response is ISyncResponse<T> typedResponse)
        {
            if (typedResponse.IsGap && typedResponse.Snapshot != null)
            {
                _confirmedSnapshot = typedResponse.Snapshot;

                var toRemove = _buffer.Keys.Where(k => k <= typedResponse.Snapshot.GSI).ToList();
                foreach (var key in toRemove)
                    _buffer.Remove(key);
                _contiguous.Clear();
            }
        
            if (typedResponse.Ops != null && typedResponse.Ops.Count > 0)
            {
                foreach (var op in typedResponse.Ops)
                {
                    _buffer[op.GSI] = op;
                    if (op.GSI > _lastServerIndex)
                        _lastServerIndex = op.GSI;
                }
            }
            AdvanceContiguous();
        }
    }

    //Attempt to move _lastContiguousIndex
    private void AdvanceContiguous()
    {
        while (_buffer.TryGetValue(_lastContiguousIndex + 1, out var next))
        {
            _buffer.Remove(_lastContiguousIndex + 1);
            _contiguous.Enqueue(next);
            _lastContiguousIndex++;
            NewCommandAdded.Invoke(next);
        }
    }

    //Apply all confirmed commands for the disk save(Writer).
    public T ProjectAndCollapse(T baseState, IEnumerable<IPlayerOp> localCommands, out long maxDSI)
    {
        maxDSI = 0;
        var effectiveBase = _confirmedSnapshot != null ? _confirmedSnapshot : baseState;
        var result = effectiveBase.DeepClone();

        var confirmedOps = _contiguous.ToList();

        var allOps = confirmedOps
            .Concat(localCommands ?? Enumerable.Empty<IPlayerOp>())
            .OrderBy(op => op.GSI <= 0 ? long.MaxValue : op.GSI)
            .ThenBy(op => op.DSI)
            .ToList();

        var hash = new HashSet<string>();
        foreach (var op in allOps)
        {
            if (!hash.Add(op.OpId)) continue;
            if (op is IApplyTo<T> applier)
            {
                applier.Apply(result);

                if (op.GSI > 0)
                    result.GSI = op.GSI;

                if (op.SessionId == AppSession.Id)
                    maxDSI = Math.Max(maxDSI, op.DSI);
            }
        }
        hash.Clear();
        _savedDSI = result.DSI;
        _savedGSI = result.GSI;

        return result;
    }

    //Clear recently saved ops
    public void Clear(long gsi)
    {
        if (_confirmedSnapshot != null && _confirmedSnapshot.GSI <= gsi)
            _confirmedSnapshot = null;

        var toRemove = _buffer.Keys.Where(k => k <= gsi).ToList();
        foreach (var key in toRemove)
            _buffer.Remove(key);

        while (_contiguous.Count > 0 && _contiguous.Peek().GSI <= gsi)
        {
            _contiguous.Dequeue();
        }

        _lastContiguousIndex = gsi;
    }

    private class NetworkLock : IDisposable
    {
        private readonly EntityInbox<T> _inbox;
        public NetworkLock(EntityInbox<T> inbox)
        {
            _inbox = inbox;
            _inbox._activeNetworkRequests++;
        }
        public void Dispose() => _inbox._activeNetworkRequests--;
    }
}

public enum EntitySyncStatus
{
    Fine,
    Pending,
    NeedSync,
    Error
}