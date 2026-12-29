namespace Bloxstrap.Enums
{
    /// <summary>
    /// 窗口玻璃材质（与配色主题解耦）：液态玻璃、系统毛玻璃、亚克力、纯色
    /// </summary>
    public enum BackdropMode
    {
        /// <summary>液态玻璃：亚克力模糊 + 主题染色 + 边缘高光折射感</summary>
        LiquidGlass = 0,

        /// <summary>系统毛玻璃：Windows 11 Mica</summary>
        Mica = 1,

        /// <summary>亚克力：更明显的模糊与通透感</summary>
        Acrylic = 2,

        /// <summary>纯色：不透明背景，不使用任何模糊效果</summary>
        Solid = 3
    }
}
