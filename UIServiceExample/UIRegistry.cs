using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct UIControllerSettings<T> where T : UIBase
{
    public UIType LayerType;
    public List<T> Prefabs;
}

[CreateAssetMenu(fileName = "UIRegistry", menuName = "Registries/UI")]
public class UIRegistry : ScriptableObject
{
    [SerializeField] private UIControllerSettings<UIScreen> _screensSettings;
    [SerializeField] private UIControllerSettings<UIWindow> _windowsSettings;
    [SerializeField] private UIControllerSettings<UIStatic> _staticSettings;

    public UIControllerSettings<UIScreen> ScreenSettings => _screensSettings;
    public UIControllerSettings<UIWindow> WindowSettings => _windowsSettings;
    public UIControllerSettings<UIStatic> StaticSettings => _staticSettings;
}
