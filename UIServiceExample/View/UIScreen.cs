using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Core.UIService
{
    public class UIScreen : UIBase
    {
        public override async UniTask Show(IAnimatorData data)
        {
            gameObject.SetActive(true);
            _canvas.enabled = true;
            if (_animator != null)
                await _animator.PlayOpen(data);
        }

        public override async UniTask Hide(IAnimatorData data)
        {
            if (_animator != null)
                await _animator.PlayClose(data);

            _canvas.enabled = false;
            OnClose();
        }
    }
}