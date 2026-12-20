namespace UPandaGF
{
    /// <summary>
    /// 每个根节点单独使用的启动登记表。未填写的项沿用框架默认实现。
    /// GameServices 构造时读取一次，之后修改登记表不会替换正在使用的服务。
    /// 外部实例由提供方保持有效并在根节点关闭完成后释放。
    /// </summary>
    public sealed class GameServiceRegistry
    {
        /// <summary>供 UI、音频、池和本地化取资源。场景资源准备仍由 AssetsLoader 负责。</summary>
        public IAssetService Assets { get; set; }
        public ISaveService Saves { get; set; }
        public ILogService Log { get; set; }
        public IAudioService Audio { get; set; }
        /// <summary>外部 HTTP 服务可由多个模块共享，关闭根节点不会取消它的全部请求。</summary>
        public IHttpService Http { get; set; }
        /// <summary>仅替换设备读取，保留框架的输入上下文、改键和暂停逻辑。</summary>
        public IInputBackend InputBackend { get; set; }
    }

    /// <summary>
    /// 在 UPGameRoot 同一物体上挂载实现此接口的组件。Services 阶段按组件顺序调用已启用的安装器。
    /// 此时服务尚未就绪，不要在 Install 中等待根节点启动。多次填写同一项时，最后一次赋值生效。
    /// </summary>
    public interface IGameServiceInstaller
    {
        void Install(GameServiceRegistry registrations);
    }
}
