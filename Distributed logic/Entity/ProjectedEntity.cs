using System;
using System.Collections.Generic;
using UnityEngine;

public interface IProjectedEntity
{
    void Rebuild();
    void Apply(IPlayerOp op);
    void Apply(List<IPlayerOp> ops);
    string EntityId { get; }
    event Action OnChange;
}

public interface IProjectedEntity<out T> : IProjectedEntity
{
    T Value { get; }
}

public class ProjectedEntity<T> : IProjectedEntity<T> where T : class, IDeepCloneable<T>
{
    private T _base;
    private T _projected;
    private HashSet<string> _appliedOps = new();

    public T Value => _projected;

    public string EntityId => _entityId;

    private readonly LocalCommandsQueue _queue;
    private readonly Func<T> _baseProvider;
    private readonly Func<IEntityInbox> _inboxProvider;
    private string _entityId;

    public event Action OnChange;
    public ProjectedEntity(string entityId, LocalCommandsQueue queue,
                            Func<T> baseProvider,
                            Func<IEntityInbox> inboxProvider)
    {
        _entityId = entityId;
        _queue = queue;
        _baseProvider = baseProvider;
        _inboxProvider = inboxProvider;

        _queue.OnNewOp += OnQueueCommand;
        _inboxProvider().NewCommandAdded += OnNewInboxCommand;

        Rebuild();
    }

    private void OnQueueCommand(IPlayerOp op)
    {
        if (!op.EntityId.Equals(_entityId)) return;
        if (_projected == null) return;

        Apply(op);
        OnChange?.Invoke();
    }

    private void OnNewInboxCommand(IPlayerOp op)
    {
        if (_projected == null) return;

        Apply(op);
        OnChange?.Invoke();
    }

    public void Reset(string id)
    {
        _entityId = id;
        Rebuild();
    }

    public void Rebuild()
    {
        if (string.IsNullOrEmpty(_entityId)) return;
        _appliedOps.Clear();

        _base = _baseProvider();
        var inbox = _inboxProvider();

        if (inbox is IEntityInbox<T> typedInbox)
        {
            var serverSnapshot = typedInbox.Snapshot;
            _projected = serverSnapshot != null
                ? serverSnapshot.DeepClone()
                : _base.DeepClone();

            if (_projected == null) return;

            foreach (var op in typedInbox.GetPendingOps())
            {
                Apply(op);
            }
        }

        if (_projected == null) return;

        var localOps = _queue.GetOpsForEntity(_entityId);
        foreach (var op in localOps)
        {
            Apply(op);
        }
        OnChange?.Invoke();
    }

    public void Apply(List<IPlayerOp> ops)
    {
        if (_projected == null) return;
        foreach(var op in ops)
        {
            Apply(op);
        }
        OnChange?.Invoke();
    }

    public void Apply(IPlayerOp op)
    {
        if (!_appliedOps.Add(op.OpId)) return;

        if (op is IApplyTo<T> applier)
            applier.Apply(_projected);
    }
}