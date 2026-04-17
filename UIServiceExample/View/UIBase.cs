using Cysharp.Threading.Tasks;
using UnityEngine;
using System;

namespace Core.UIService
{
    public abstract class UIBase : MonoBehaviour, IInit, IDisposable
    {
        public virtual Type Type => GetType();
        protected Canvas _canvas;
        protected CanvasGroup _group;

        protected IWindowAnimator _animator;

        public event Action Closed;

        public virtual UniTask Initialize()
        {
            _canvas = GetComponent<Canvas>();
            _group = GetComponent<CanvasGroup>();
            _animator = GetComponent<IWindowAnimator>();
            _canvas.worldCamera = Camera.main;
            return UniTask.CompletedTask;
        }
        public virtual async UniTask Show(IAnimatorData data)
        {
            gameObject.SetActive(true);
            _canvas.enabled = true;

            if (_animator != null)
                await _animator.PlayOpen();
        }

        public virtual async UniTask Hide(IAnimatorData data)
        {
            if (_animator != null)
                await _animator.PlayClose();

            _canvas.enabled = false;
            OnClose();
        }

        public virtual void SetSortOrder(int sortingOrder)
        {
            _canvas.sortingOrder = sortingOrder;
        }
        public virtual void HandleUpdate()
        {

        }
        public virtual void HandleLateUpdate()
        {

        }
        protected virtual void OnClose()
        {
            Closed?.Invoke();
        }
        public virtual void Dispose() { }
    }

    public interface IUITransitionData { }
    public interface IUIData { }
    public class EmptyUIData : IUITransitionData { }
    public interface IUIDataReceiver
    {
        UniTask ApplyData(IUITransitionData data);
    }
    public interface IPrewarmableWindow
    {
        UniTask Prewarm();
    }
}