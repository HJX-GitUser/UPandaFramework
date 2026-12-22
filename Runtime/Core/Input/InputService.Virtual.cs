using System;
using System.Collections.Generic;
using UnityEngine;

namespace UPandaGF
{
    public sealed partial class InputService : IVirtualInputService
    {
        private List<VirtualControl> virtualControls;
        bool IVirtualInputService.IsAvailable => !disposed;

        private struct VirtualSample
        {
            public float Value;
            public bool Pressed => Value >= 0.5f;
            public bool WasPressed;
            public bool Down;
            public bool Up;
        }

        private sealed class VirtualControl : IVirtualControl
        {
            private InputService owner;
            public readonly string Action;
            public readonly string Context;
            private VirtualSample pending;
            private VirtualSample current;
            private int sampledFrame = -1;
            private int pendingFrame = -1;

            public VirtualControl(InputService owner, string action, string context)
            {
                this.owner = owner;
                Action = action;
                Context = context;
            }

            public void SetValue(float value)
            {
                if (owner == null || owner.Find(Action, Context) == null)
                {
                    Reset();
                    return;
                }
                int frame = Time.frameCount;
                PrepareFrame(frame == sampledFrame ? frame + 1 : frame);
                bool pressed = pending.Pressed;
                pending.Value = float.IsNaN(value) ? 0f : Mathf.Clamp(value, -1f, 1f);
                pending.Down |= !pressed && pending.Pressed;
                pending.Up |= pressed && !pending.Pressed;
            }

            private void PrepareFrame(int frame)
            {
                if (pendingFrame == frame) return;
                pendingFrame = frame;
                pending.WasPressed = pending.Pressed;
                pending.Down = pending.Up = false;
            }

            public VirtualSample Sample(int frame)
            {
                if (sampledFrame != frame)
                {
                    PrepareFrame(frame);
                    sampledFrame = frame;
                    current = pending;
                }
                return current;
            }

            public void Reset()
            {
                pendingFrame = sampledFrame = -1;
                pending = current = default;
            }

            public void Dispose()
            {
                owner?.virtualControls.Remove(this);
                owner = null;
                Reset();
            }
        }

        public IVirtualControl CreateVirtualControl(string action, string context = InputContexts.Gameplay)
        {
            if (disposed) throw new ObjectDisposedException(nameof(InputService));
            if (string.IsNullOrWhiteSpace(action)) throw new ArgumentException(nameof(action));
            if (string.IsNullOrWhiteSpace(context)) throw new ArgumentException(nameof(context));
            var control = new VirtualControl(this, action, context);
            if (virtualControls == null) virtualControls = new List<VirtualControl>();
            virtualControls.Add(control);
            return control;
        }

        private VirtualSample ReadVirtual(InputBinding binding)
        {
            VirtualSample sample = default;
            if (virtualControls == null) return sample;
            foreach (var control in virtualControls)
            {
                if (control.Action != binding.action || control.Context != binding.context) continue;
                var source = control.Sample(Time.frameCount);
                if (Mathf.Abs(source.Value) > Mathf.Abs(sample.Value)) sample.Value = source.Value;
                sample.WasPressed |= source.WasPressed;
                sample.Down |= source.Down;
                sample.Up |= source.Up;
            }
            return sample;
        }

        private void ResetVirtual(string context, string action = null)
        {
            if (virtualControls == null) return;
            foreach (var control in virtualControls)
                if (control.Context == context && (action == null || control.Action == action)) control.Reset();
        }

        private void ReleaseVirtual()
        {
            if (virtualControls == null) return;
            while (virtualControls.Count != 0) virtualControls[virtualControls.Count - 1].Dispose();
            virtualControls = null;
        }
    }
}
