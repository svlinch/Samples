using Firebase.Firestore;
using System;
using System.Collections.Generic;

public abstract class SyncableEntity<T> : IDeepCloneable<T>, ISequenceIndexed
{
    [FirestoreProperty] protected Dictionary<string, LocalIdInfo> SequenceIndexes { get; set; } = new();

    public long DSI
    {
        get => SequenceIndexes.TryGetValue(AppSession.Id, out var info) ? info.DSI : 0;
        set => GetOrCreateInfo().DSI = value;
    }

    public long GSI
    {
        get => SequenceIndexes.TryGetValue(AppSession.Id, out var info) ? info.GSI : 0;
        set => GetOrCreateInfo().GSI = value;
    }

    public EntitySyncStatus SyncStatus { get; private set; }
    public event Action<EntitySyncStatus> SyncStatusChanged;
    public void SetSyncStatus(EntitySyncStatus status)
    {
        if (SyncStatus == status) return;
        SyncStatus = status;
        SyncStatusChanged?.Invoke(status);
    }

    private LocalIdInfo GetOrCreateInfo()
    {
        if (!SequenceIndexes.TryGetValue(AppSession.Id, out var info))
        {
            info = new LocalIdInfo();
            SequenceIndexes[AppSession.Id] = info;
        }
        return info;
    }

    public abstract T DeepClone();
}

[FirestoreData]
public class LocalIdInfo
{
    [FirestoreProperty] public long DSI { get; set; }
    [FirestoreProperty] public long GSI { get; set; }
}