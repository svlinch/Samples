using UnityEngine;
using Cysharp.Threading.Tasks;

namespace Core.UIService
{
    public interface IAnimatorData { }
    public interface IWindowAnimator
    {
        UniTask PlayOpen(IAnimatorData data = null);
        UniTask PlayClose(IAnimatorData data = null);
    }
    public interface IWindowAnimator<TData> : IWindowAnimator where TData : IAnimatorData
    {
        UniTask PlayOpen(TData data);
        UniTask PlayClose(TData data);
    }

    public abstract class UIAnimatorBase<TData> : MonoBehaviour, IWindowAnimator<TData> where TData : IAnimatorData
    {
        async UniTask IWindowAnimator.PlayOpen(IAnimatorData data)
        {
            if (data is TData typedData)
                await PlayOpen(typedData);
            else
                await PlayOpen(default);
        }

        async UniTask IWindowAnimator.PlayClose(IAnimatorData data)
        {
            if (data is TData typedData)
                await PlayClose(typedData);
            else
                await PlayClose(default);
        }
        public abstract UniTask PlayOpen(TData data);
        public abstract UniTask PlayClose(TData data);
    }
}