using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using VContainer;

namespace Core.UIService
{
    public class UIScreensController : IUIController
    {
        [Inject] private readonly IObjectResolver _resolver;
        [Inject] private readonly UIRoots _uiRoots;
        [Inject] private readonly UIRegistry _uiRegistry;

        private UIViewFactory<UIScreen> _factory;
        private UIScreen _current;
        private bool _isTransitioning;

        public IEnumerable<Type> GetSupportedTypes() => _factory.Types;
        public bool CanShow<T>() where T : UIBase => !_isTransitioning;

        public UniTask Initialize()
        {
            _factory = new UIViewFactory<UIScreen>(_resolver, _uiRoots.GetRoot(UIType.Screen), _uiRegistry.ScreenSettings.Prefabs);
            _factory.WarmupWindows().Forget();
            return UniTask.CompletedTask;
        }

        public async UniTask Hide<T>() where T : UIBase
        {
            if (_isTransitioning) return;
            using (new TransitionLock(this))
            {
                var window = await _factory.GetOrCreate(typeof(T));
                if (window != null)
                {
                    await window.Hide(default);
                }
            }
        }

        public void HandleUpdate()
        {
            _current?.HandleUpdate();
        }
        public void HandleLateUpdate()
        {
            _current?.HandleLateUpdate();
        }

        public async UniTask<T> Show<T>() where T : UIBase
            => await ShowInternal<T>(default, false);

        public async UniTask<T> Show<T>(IUITransitionContext context) where T : UIBase
            => await ShowInternal<T>(context, true);

        private async UniTask<T> ShowInternal<T>(IUITransitionContext context, bool hasData) where T : UIBase
        {
            if (_isTransitioning) return null;

            using (new TransitionLock(this))
            {
                var next = await _factory.GetOrCreate(typeof(T));
                if (_current == next) return null;

                if (hasData && next is IUIDataReceiver receiver)
                {
                    await receiver.ApplyData(context.RawContent);
                }

                var hideTask = _current != null ? _current.Hide(context.ExitAnimatorData) : UniTask.CompletedTask;
                var showTask = next.Show(context.EnterAnimatorData);

                await UniTask.WhenAll(hideTask, showTask);

                _current = next;
                return _current as T ?? throw new InvalidCastException();
            }
        }

        private class TransitionLock : IDisposable
        {
            private readonly UIScreensController _controller;
            public TransitionLock(UIScreensController controller)
            {
                _controller = controller;
                _controller._isTransitioning = true;
            }
            public void Dispose() => _controller._isTransitioning = false;
        }
    }
}