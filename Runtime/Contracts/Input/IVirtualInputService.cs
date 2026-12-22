using System;

namespace UPandaGF
{
    public interface IVirtualInputService
    {
        bool IsAvailable { get; }
        IVirtualControl CreateVirtualControl(string action, string context = InputContexts.Gameplay);
    }

    public interface IVirtualControl : IDisposable
    {
        void SetValue(float value);
        void Reset();
    }
}
