using System;
using System.Collections.Generic;
using System.Reflection;

namespace UPandaGF
{
    /// <summary>特性查询只缓存元数据。只有成功注册的类型才可占用路径，直至热更重置。</summary>
    internal sealed class UIPanelRegistry
    {
        private readonly Dictionary<Type, UILoadInfoAttribute> loadInfoCache = new Dictionary<Type, UILoadInfoAttribute>();
        private readonly Dictionary<string, Type> panelTypesByPath = new Dictionary<string, Type>();

        internal UILoadInfoAttribute GetLoadInfo(Type panelType)
        {
            if (panelType == null) return null;
            if (loadInfoCache.TryGetValue(panelType, out UILoadInfoAttribute cached)) return cached;
            UILoadInfoAttribute info = panelType.GetCustomAttribute<UILoadInfoAttribute>();
            loadInfoCache[panelType] = info;
            return info;
        }

        /// <summary>
        /// 注册一个面板类型。热更新程序集加载完成后调用；重复注册同类型是幂等的。
        /// </summary>
        internal bool TryRegister(Type panelType, ILogService log, out UILoadInfoAttribute info)
        {
            info = null;
            if (panelType == null || !typeof(BasePanel).IsAssignableFrom(panelType) ||
                panelType.IsAbstract || panelType.ContainsGenericParameters)
            {
                log.Error("[UIManager] 注册面板失败，类型必须是可实例化的 BasePanel：" + panelType);
                return false;
            }

            info = GetLoadInfo(panelType);
            if (info == null || string.IsNullOrEmpty(info.loadPath))
            {
                log.Error("[UIManager] 注册面板失败，缺少有效 UILoadInfo：" + panelType.Name);
                return false;
            }
            if (panelTypesByPath.TryGetValue(info.loadPath, out Type existing) &&
                existing != null && existing != panelType)
            {
                log.Error("[UIManager] 同一路径不能绑定不同面板类型：" + info.loadPath
                          + "，现有 " + existing.Name + "，新 " + panelType.Name);
                return false;
            }

            panelTypesByPath[info.loadPath] = panelType;
            return true;
        }

        /// <summary>
        /// 扫描热更新程序集内的 BasePanel 类型并注册。反射失败按类型逐个隔离。
        /// </summary>
        internal int RegisterPanels(Assembly assembly, ILogService log)
        {
            if (assembly == null) return 0;
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types;
            }
            catch (Exception e)
            {
                log.LogException(e);
                return 0;
            }

            int registered = 0;
            for (int i = 0; i < types.Length; i++)
            {
                Type type = types[i];
                if (type == null || !typeof(BasePanel).IsAssignableFrom(type)) continue;
                if (TryRegister(type, log, out _)) registered++;
            }
            return registered;
        }

        internal Type ResolvePanelType(string loadPath, ILogService log)
        {
            if (string.IsNullOrEmpty(loadPath)) return null;
            if (panelTypesByPath.TryGetValue(loadPath, out Type type) && type != null) return type;

            // 未显式注册时，从已加载程序集按路径兜底扫描一次（热更程序集加载后即可用）。
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Assembly assembly = assemblies[i];
                if (assembly == null || assembly.IsDynamic) continue;
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch (Exception) { continue; }

                for (int j = 0; j < types.Length; j++)
                {
                    Type candidate = types[j];
                    if (candidate == null || candidate.IsAbstract || candidate.ContainsGenericParameters ||
                        !typeof(BasePanel).IsAssignableFrom(candidate)) continue;
                    UILoadInfoAttribute info = GetLoadInfo(candidate);
                    if (info != null && info.loadPath == loadPath && TryRegister(candidate, log, out _))
                        return candidate;
                }
            }
            return null;
        }

        internal void Clear()
        {
            loadInfoCache.Clear();
            panelTypesByPath.Clear();
        }
    }
}
