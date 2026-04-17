using System;
using System.Collections.Generic;
using VContainer;
using Cysharp.Threading.Tasks;

namespace Core.UIService
{
    public enum UIType
    {
        Screen,
        Window,
        Static
    }

    public interface IUIController : IInit
    {
        UniTask Hide<T>() where T : UIBase;
        UniTask<T> Show<T>() where T : UIBase;
        UniTask<T> Show<T>(IUITransitionContext context) where T : UIBase;
        bool CanShow<T>() where T : UIBase;
        IEnumerable<Type> GetSupportedTypes();
        void HandleUpdate();
        void HandleLateUpdate();
    }

    public interface IUITransitionContext
    {
        IAnimatorData EnterAnimatorData { get; }
        IAnimatorData ExitAnimatorData { get; }
        IUITransitionData RawContent { get; }
    }

    public class UITransitionArgs<TData> : IUITransitionContext where TData : IUITransitionData
    {
        public IAnimatorData EnterAnimatorData { get; set; }
        public IAnimatorData ExitAnimatorData { get; set; }
        public TData NewWindowData { get; set; }

        IUITransitionData IUITransitionContext.RawContent => NewWindowData;

        public UITransitionArgs(TData newWindowData, IAnimatorData exitAnimation, IAnimatorData enterAnimation)
        {
            NewWindowData = newWindowData;
            ExitAnimatorData = exitAnimation;
            EnterAnimatorData = enterAnimation;
        }
    }

    public class UIService : IInit
    {
        [Inject] private readonly IReadOnlyList<IUIController> _services;

        private readonly Dictionary<Type, IUIController> _routing = new();

        public async UniTask Initialize()
        {
            await initializeControllers();
            register();

            async UniTask initializeControllers()
            {
                await UniTask.WhenAll(_services.Select(s => s.Initialize()));
            }

            void register()
            {
                foreach (var controller in _services)
                {
                    foreach (var type in controller.GetSupportedTypes())
                    {
                        _routing[type] = controller;
                    }
                }
            }
        }

        public async UniTask Hide<T>() where T : UIBase
        {
            var controller = GetController(typeof(T));
            await controller.Hide<T>();
        }

        public async UniTask<T> Show<T>() where T : UIBase
        {
            var controller = GetController(typeof(T));
            return await controller.Show<T>();
        }

        public async UniTask<T> Show<T>(IUITransitionContext data) where T : UIBase
        {
            var controller = GetController(typeof(T));
            return await controller.Show<T>(data);
        }

        public bool CanShow<T>() where T : UIBase => _routing.TryGetValue(typeof(T), out var c) && c.CanShow<T>();

        public void HandleUpdate()
        {
            foreach (var controller in _services)
            {
                controller.HandleUpdate();
            }
        }

        public void HandleLateUpdate()
        {
            foreach (var controller in _services)
            {
                controller.HandleLateUpdate();
            }
        }

        private IUIController GetController(Type type)
        {
            if (!_routing.TryGetValue(type, out var controller))
                throw new Exception($"No controller for {type}");

            return controller;
        }
    }
}