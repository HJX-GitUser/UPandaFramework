using System;
using UnityEngine;

namespace UPandaGF
{
    public enum GestureEvent
    {
        None, Pressed, Tapped, HoldStarted, HoldReleased, Canceled
    }

    public sealed class InputGesture
    {
        private readonly string action;
        private readonly string modifier;
        private readonly string context;
        private readonly float holdSeconds;
        private bool tracking;
        private double started;

        public bool IsHolding { get; private set; }

        public InputGesture(string action, float holdSeconds = 0.5f, string modifier = null,
            string context = InputContexts.Gameplay)
        {
            if (string.IsNullOrWhiteSpace(action)) throw new ArgumentException(nameof(action));
            if (string.IsNullOrWhiteSpace(context)) throw new ArgumentException(nameof(context));
            if (!(holdSeconds > 0f) || float.IsInfinity(holdSeconds))
                throw new ArgumentOutOfRangeException(nameof(holdSeconds));
            this.action = action;
            this.modifier = modifier;
            this.context = context;
            this.holdSeconds = holdSeconds;
        }

        public GestureEvent Sample(IInputService input) => Sample(input, Time.unscaledTimeAsDouble);

        public GestureEvent Sample(IInputService input, double unscaledTime)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (!string.IsNullOrEmpty(modifier) && !input.GetButton(modifier, context))
            {
                bool releasedTogether = tracking && input.GetButtonUp(modifier, context)
                    && input.GetButtonUp(action, context) && !input.GetButton(action, context);
                if (!releasedTogether) return Cancel();
            }

            bool down = input.GetButtonDown(action, context);
            if (down)
            {
                started = unscaledTime;
                IsHolding = false;
                tracking = true;
            }
            if (!tracking) return GestureEvent.None;

            bool reached = unscaledTime - started >= holdSeconds;
            if (!input.GetButton(action, context))
            {
                if (!input.GetButtonUp(action, context)) return Cancel();
                bool held = reached || IsHolding;
                Reset();
                return held ? GestureEvent.HoldReleased : GestureEvent.Tapped;
            }
            if (reached && !IsHolding)
            {
                IsHolding = true;
                return GestureEvent.HoldStarted;
            }
            return down ? GestureEvent.Pressed : GestureEvent.None;
        }

        private GestureEvent Cancel()
        {
            if (!tracking) return GestureEvent.None;
            Reset();
            return GestureEvent.Canceled;
        }

        public void Reset()
        {
            tracking = false;
            IsHolding = false;
        }
    }
}
