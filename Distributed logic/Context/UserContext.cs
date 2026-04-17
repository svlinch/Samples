using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using VContainer;

public interface IUserContext : IDisposable
{
    IEnumerable<IEntitySetCommon> GetAll();
    IEntitySetCommon GetEntitySet(EntityType type);
    IEntitySet<T> GetTypedEntitySet<T>(EntityType type) where T : SyncableEntity<T>;
    LocalCommandsQueue LocalQueue { get; }
    IRepositotyService Repository { get; }
    IStorageService Storage { get; }
    IBackgroundRequestService BackgroundRequests { get; }
    CancellationToken GlobalCTS { get; }
}

public class UserContext : IUserContext
{
    [Inject] private readonly IStorageService _storage;
    [Inject] private readonly EventService _eventService;
    [Inject] private readonly IBackgroundRequestService _backgroundRequests;
    [Inject] private readonly LocalCommandsQueue _commandsQueue;
    [Inject] private readonly IRepositotyService _repository;

    private readonly CancellationTokenSource _globalCTS = new();

    private Dictionary<EntityType, IEntitySetCommon> _sets = new();

    public LocalCommandsQueue LocalQueue => _commandsQueue;
    public IRepositotyService Repository => _repository;
    public IStorageService Storage => _storage;
    public IBackgroundRequestService BackgroundRequests => _backgroundRequests;

    public CancellationToken GlobalCTS => _globalCTS.Token;

    public UserContext()
    {
        initSets();

        void initSets()
        {
            _sets.Add(EntityType.Profile, new EntitySet<PlayerProfile>(this, new StorageKeyBuilder<PlayerProfile>(),
                                                    new PlayerProfileProvider()));
            _sets.Add(EntityType.LocalProfile, new EntitySet<LocalProfile>(this, new StorageKeyBuilder<LocalProfile>(),
                                                    new PlayerLocalProfileProvider()));
            _sets.Add(EntityType.PackProgress, new EntitySet<CardsPackProgress>(this, new StorageKeyBuilder<CardsPackProgress>(),
                                                    new PackProgressProvider(_repository, _storage)));
            _sets.Add(EntityType.PackData, new EntitySet<CardsPackData>(this, new StorageKeyBuilder<CardsPackData>(),
                                                    new PackDataProvider(_repository, _storage)));
        }
    }

    public IEnumerable<IEntitySetCommon> GetAll() => _sets.Values;
    public IEntitySetCommon GetEntitySet(EntityType type)
    {
        if (_sets.TryGetValue(type, out var entitySet)) return entitySet;
        return null;
    }

    public IEntitySet<T> GetTypedEntitySet<T>(EntityType type) where T: SyncableEntity<T>
    {
        if (_sets.TryGetValue(type, out var set) && set is IEntitySet<T> typedSet) return typedSet;
        return null;
    }

    public void Dispose()
    {
        if (_globalCTS.IsCancellationRequested) return;

        _globalCTS.Cancel();
        _globalCTS.Dispose();

        _backgroundRequests.Dispose();
        _repository.Dispose();
        _commandsQueue.Dispose();
    }
}

public interface IEntitySetCommon
{
    UniTask Initialize(string id, CancellationToken cts);
    IEntityCoordinator GetOrCreate(string id);
    IEnumerable<IEntityCoordinator> GetAll();
}

public interface IEntitySet<T> : IEntitySetCommon where T: SyncableEntity<T>
{
    IEntityCoordinator<T> GetOrCreateTyped(string id);
    IEntityCoordinator<T> SetFromData(string id, T data);
}

public class EntitySet<T> : IEntitySet<T> where T : SyncableEntity<T>
{
    private readonly IUserContext _context;
    private readonly StorageKeyBuilder<T> _keyBuilder;
    private readonly IContentProvider<T> _provider;

    private Dictionary<string, IEntityCoordinator> _entities;

    public bool TryGet(string id, out IEntityCoordinator result)
    {
        return _entities.TryGetValue(id, out result);
    }

    public async UniTask Initialize(string id, CancellationToken cts)
    {
        var result = GetOrCreate(id);
        await result.EnsureLoaded(cts);
    }

    public IEntityCoordinator GetOrCreate(string id) => GetOrCreateTyped(id);
    public IEntityCoordinator<T> GetOrCreateTyped(string id)
    {
        if (!_entities.TryGetValue(id, out var result))
        {
            result = new EntityCoordinator<T>(
                id,
                (idFromCoord, cts) => _context.Storage.Load<T>(_keyBuilder.BuildKey(idFromCoord), cts),
                (id, data, cts) => _context.Storage.Save(_keyBuilder.BuildKey(id), data, cts),
                _provider,
                _context.LocalQueue
            );
            _entities.Add(id, result);
        }
        return (IEntityCoordinator<T>)result;
    }

    public IEntityCoordinator<T> SetFromData(string id, T data)
    {
        if (_entities.TryGetValue(id, out var existing))
        {
            return (IEntityCoordinator<T>)existing;
        }

        var result = new EntityCoordinator<T>(
                id,
                (idFromCoord, cts) => _context.Storage.Load<T>(_keyBuilder.BuildKey(idFromCoord), cts),
                (id, data, cts) => _context.Storage.Save(_keyBuilder.BuildKey(id), data, cts),
                _provider,
                _context.LocalQueue
            );

        result.Seed(data);
        _entities.Add(id, result);
        return result;
    }

    public EntitySet(IUserContext context, StorageKeyBuilder<T> builder, IContentProvider<T> factory)
    {
        _entities = new Dictionary<string, IEntityCoordinator>();
        _context = context;
        _keyBuilder = builder;
        _provider = factory;
    }

    public IEnumerable<IEntityCoordinator> GetAll() => _entities.Values;
}

public interface IEntityCoordinator
{
    string Id { get; }
    UniTask EnsureLoaded(CancellationToken cts);
    UniTask EnsureSaved(CancellationToken cts);
    ISequenceIndexed BaseIndexed { get; }
    IEntityInbox Inbox { get; }
    IProjectedEntity Projected { get; }
    bool HasChanges { get; }
    bool IsReadyToWrite { get; }
    void SetSyncStatus(EntitySyncStatus status);
}

public interface IEntityCoordinator<T> : IEntityCoordinator where T : class
{
    T GetProjection();
}

public class EntityCoordinator<T> : IEntityCoordinator<T> where T: SyncableEntity<T>
{
    private readonly LocalCommandsQueue _commandsQueue;
    private readonly IContentProvider<T> _provider;

    private readonly Func<string, CancellationToken, UniTask<T>> _loader;
    private readonly Func<string, string, CancellationToken, UniTask> _save;

    private readonly string _id;

    private T _baseState;
    private EntityInbox<T> _inbox;
    private ProjectedEntity<T> _projectedEntity;

    private bool _isLoaded;
    private bool _saveInProcess;
    private bool _isLocalOnly;

    public string Id => _id;
    public ISequenceIndexed BaseIndexed => _baseState;
    public IEntityInbox Inbox => _inbox;
    public IProjectedEntity Projected => _projectedEntity;
    public T GetProjection() => _projectedEntity.Value;

    public bool HasChanges => _isLoaded && !_saveInProcess && CheckChanges();
    public bool IsReadyToWrite => _isLoaded && CheckReadiness();

    private bool CheckChanges()
    {
        if (_commandsQueue.GetConfirmedForEntity(_id).Count > 0) return true;
        return _inbox.HasChanges;
    }

    private bool CheckReadiness()
    {
        if (_isLocalOnly) return true;
        return _inbox.ReadyToWrite;
    }

    public EntityCoordinator(string id, 
                             Func<string, CancellationToken, UniTask<T>> loader, 
                             Func<string, string, CancellationToken, UniTask> save, 
                             IContentProvider<T> provider,
                             LocalCommandsQueue commandsQueue)
    {
        _id = id;
        _loader = loader;
        _save = save;
        _provider = provider;
        _commandsQueue = commandsQueue;
    }

    public void SetSyncStatus(EntitySyncStatus status) => _baseState.SetSyncStatus(status);
    public void Seed(T data)
    {
        _baseState = data; 
        _inbox = new EntityInbox<T>(_baseState.DSI, _baseState.GSI, 3);
        _projectedEntity = new ProjectedEntity<T>(_id, _commandsQueue,
                                                  () => _baseState,
                                                  () => _inbox);
        _isLoaded = true;
    }

    public async UniTask EnsureLoaded(CancellationToken cts)
    {
        if (_isLoaded)
        {
            return;
        }

        var currentState = await _loader(_id, cts);
        cts.ThrowIfCancellationRequested();

        if (currentState == null)
        {
            currentState = await _provider.Build(_id, cts);
        }

        _baseState = currentState;

        _inbox = new EntityInbox<T>(_baseState.DSI, _baseState.GSI,3);
        _projectedEntity = new ProjectedEntity<T>(_id, _commandsQueue,
                                                  () => _baseState,
                                                  () => _inbox);
        _isLoaded = true;
    }

    public async UniTask EnsureSaved(CancellationToken cts)
    {
        //TODO: auto load vs load intent
        if (!_isLoaded) return;
        if (_saveInProcess) return;

        _saveInProcess = true;

        var result = _inbox.ProjectAndCollapse(_baseState, _commandsQueue.GetConfirmedForEntity(_id), out var dsi);
        var data = await UniTask.RunOnThreadPool(() => JsonConvert.SerializeObject(result), cancellationToken: cts);

        cts.ThrowIfCancellationRequested();

        await _save.Invoke(_id, data, cts);

        _baseState = result;
        _commandsQueue.CleanupConfirmedUpTo(_id, dsi);
        _inbox.Clear(result.GSI);
        _inbox.TimeSaved = Time.time;

        _saveInProcess = false;
    }
}

public class StorageKeyBuilder<T>
{
    public StorageKey BuildKey(string id)
    {
        return typeof(T) switch
        {
            var t when t == typeof(PlayerProfile) => new StorageKey(StoragePath.GetProfilePath()),
            var t when t == typeof(LocalProfile) => new StorageKey(StoragePath.GetLocalProfilePath()),
            var t when t == typeof(CardsPackProgress) => new StorageKey(StoragePath.GetProgressPath(id)),
            var t when t == typeof(CardsPackData) => new StorageKey(StoragePath.GetPackPath(id)),
            _ => throw new ArgumentException($"Unknown type: {typeof(T)}")
        };
    }
}

public struct StorageKey
{
    public string Path { get; }
    public StorageKey(string path)
    {
        Path = path;
    }
}

public interface IContentProvider<T>
{
    UniTask<T> Build(string id, CancellationToken cts);
}

public class PlayerProfileProvider : IContentProvider<PlayerProfile>
{
    public async UniTask<PlayerProfile> Build(string id, CancellationToken cts)
    {
        return new PlayerProfile();
    }
}

public class PlayerLocalProfileProvider : IContentProvider<LocalProfile>
{
    public async UniTask<LocalProfile> Build(string id, CancellationToken cts)
    {
        return new LocalProfile();
    }
}

public class PackProgressProvider : IContentProvider<CardsPackProgress>
{
    private readonly IRepositotyService _repositoty;
    private readonly IStorageService _storage;
    public PackProgressProvider(IRepositotyService repository, IStorageService storage)
    {
        _repositoty = repository;
        _storage = storage;
    }

    public async UniTask<CardsPackProgress> Build(string id, CancellationToken cts)
    {
        var data = _repositoty.GetPackData(id);
        if (data == null)
        {
            data = await _storage.Load<CardsPackData>(StoragePath.GetPackPath(id), cts);
            if (data == null)
            {
                Debug.LogWarning("pack progress does not exist on disk!");
                return null;
            }
        }
        var result = new CardsPackProgress(id, data);
        return result;
    }
}

public class PackDataProvider : IContentProvider<CardsPackData>
{
    private readonly IRepositotyService _repositoty;
    private readonly IStorageService _storage;
    public PackDataProvider(IRepositotyService repository, IStorageService storage)
    {
        _repositoty = repository;
        _storage = storage;
    }

    public async UniTask<CardsPackData> Build(string id, CancellationToken cts)
    {
        var data = _repositoty.GetPackData(id);
        if (data == null)
        {
            data = await _storage.Load<CardsPackData>(StoragePath.GetPackPath(id), cts);
            if (data == null)
            {
                Debug.LogWarning("pack does not exist on disk!");
                return null;
            }
        }
        var result = new CardsPackData();
        return result;
    }
}

public enum EntityType
{
    Profile,
    PackProgress,
    LocalProfile,
    PackData
}