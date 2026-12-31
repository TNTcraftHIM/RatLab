using System;

namespace RatLab.API;

/// <summary>需要核对全员版本时，标在 BepInEx 插件类上，允许向同房玩家报告其 GUID 和版本。
/// 使用 ratlab. 前缀的插件自动参与。此声明不要求其他玩家安装该插件。</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class LobbyModuleAttribute : Attribute { }
