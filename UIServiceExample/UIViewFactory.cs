using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace Core.UIService
{
    public class UIViewFactory<TView> where TView : UIBase
    {
        private readonly IObjectResolver _resolver;
        private readonly Transform _root;

        private readonly Dictionary<Type, TView> _prefabs = new();
        private readonly Dictionary<Type, UniTask<TView>> _instances = new();
        private readonly Dictionary<Type, UniTask> _prewarmTasks = new();

        public IEnumerable<Type> Types => _prefabs.Keys;

        public UIViewFactory(IObjectResolver resolver, Transform root, IEnumerable<TView> prefabs)
        {
            _resolver = resolver;
            _root = root;

            foreach (var prefab in prefabs)
            {
                _prefabs[prefab.GetType()] = prefab;
                Debug.Log(prefab.GetType());
            }
        }

        public async UniTask WarmupWindows()
        {
            var tasks = new List<UniTask>();

            foreach (var type in _prefabs.Keys)
            {
                tasks.Add(EnsurePrewarmed(type));
                Debug.Log(type);
            }

            await UniTask.WhenAll(tasks);
        }

        private UniTask EnsurePrewarmed(Type type)
        {
            if (_prewarmTasks.TryGetValue(type, out var existing))
                return existing;

            var task = PrewarmWindow(type).Preserve();
            _prewarmTasks[type] = task;

            return task;
        }

        private async UniTask PrewarmWindow(Type type)
        {
            var instance = await GetOrInternalCreate(type);

            if (instance is IPrewarmableWindow warmable)
            {
                await warmable.Prewarm();
                Debug.Log($"{type.Name} prewarmed");
            }
        }

        public async UniTask<T> GetOrCreate<T>() where T : TView
        {
            var result = await GetOrCreate(typeof(T));
            return (T)result;
        }

        public async UniTask<TView> GetOrCreate(Type type)
        {
            await EnsurePrewarmed(type);

            return await GetOrInternalCreate(type);
        }

        private async UniTask<TView> GetOrInternalCreate(Type type)
        {
            if (_instances.TryGetValue(type, out var task))
                return await task;

            var createQuery = CreateInternal(type).Preserve();
            _instances[type] = createQuery;

            return await createQuery;
        }

        private async UniTask<TView> CreateInternal(Type type)
        {
            try
            {
                var instance = _resolver.Instantiate(_prefabs[type], _root);
                await instance.Initialize();
                return instance;
            }
            catch (Exception)
            {
                _instances.Remove(type);
                throw;
            }
        }
    }
}