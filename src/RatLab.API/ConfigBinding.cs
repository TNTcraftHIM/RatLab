using System;
using BepInEx.Configuration;

namespace RatLab.API;

/// <summary>插件初始化时集中绑定同一份配置，避免每加一项都重写文件。</summary>
public static class ConfigBinding
{
    /// <summary>仅用于同步绑定新键。沿用原自动保存策略，失败时不保存，不回滚内存中的绑定。</summary>
    public static void BindOptions(this ConfigFile config, Action<ConfigFile> bind)
    {
        if (config == null)
            throw new ArgumentNullException(nameof(config));
        if (bind == null)
            throw new ArgumentNullException(nameof(bind));

        int count = config.Count;
        bool save = config.SaveOnConfigSet;
        config.SaveOnConfigSet = false;
        try
        {
            bind(config);
        }
        finally
        {
            config.SaveOnConfigSet = save;
        }
        if (save && config.Count > count)
            config.Save();
    }
}
