using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.LowLevel;
using Devices = UnityEngine.InputSystem.InputSystem;
using Pad = UnityEngine.InputSystem.Gamepad;
#endif

namespace UPandaGF.Tests
{
    public sealed class InputExtensionsTests
    {
        private sealed class Backend : IInputBackend
        {
            public bool pressed, down, up, shift, shiftUp, control;
            public float Axis(string name) => name == "Mouse X" ? 2f : 0f;
            public bool Held(KeyCode key) => key == KeyCode.LeftShift ? shift : key == KeyCode.LeftControl ? control : pressed;
            public bool Down(KeyCode key) => key == KeyCode.Space && down;
            public bool Up(KeyCode key) => key == KeyCode.LeftShift ? shiftUp : key == KeyCode.Space && up;
            public bool TryCaptureKey(out KeyCode key) { key = KeyCode.None; return false; }
        }

        [Test]
        public void AxisFallbackRespectsZeroMappingContextAndDisposal()
        {
            using var input = new InputService(new Backend(), null);
            Assert.AreEqual(2f, input.GetAxisOrDefault("Orbit", "Mouse X"));
            using (input.PushContext(InputContexts.UI))
                Assert.AreEqual(0f, input.GetAxisOrDefault("Orbit", "Mouse X"));
            input.Bind(new InputBinding { action = "Orbit", axis = "Horizontal" });
            Assert.AreEqual(0f, input.GetAxisOrDefault("Orbit", "Mouse X"));
            input.Dispose();
            Assert.AreEqual(0f, input.GetAxisOrDefault("Other", "Mouse X"));
        }

        [Test]
        public void ChordNeedsModifierAndHonorsRebinding()
        {
            var backend = new Backend { down = true, pressed = true };
            using var input = new InputService(backend, null);
            input.Bind(new InputBinding { action = "Sprint", positive = KeyCode.LeftShift });
            var gesture = new InputGesture("Jump", modifier: "Sprint");
            Assert.AreEqual(GestureEvent.None, gesture.Sample(input, 0));
            backend.shift = true;
            Assert.AreEqual(GestureEvent.Pressed, gesture.Sample(input, 1));
            backend.down = false;
            backend.shift = false;
            backend.shiftUp = true;
            Assert.AreEqual(GestureEvent.Canceled, gesture.Sample(input, 1.1));
            input.Bind(new InputBinding { action = "Sprint", positive = KeyCode.LeftControl });
            backend.shiftUp = false;
            backend.control = true;
            backend.down = true;
            Assert.AreEqual(GestureEvent.Pressed, gesture.Sample(input, 2));
            backend.pressed = backend.down = false;
            backend.up = true;
            Assert.AreEqual(GestureEvent.Tapped, gesture.Sample(input, 2.1));

            input.Bind(new InputBinding { action = "Sprint", positive = KeyCode.LeftShift });
            backend.pressed = backend.down = backend.shift = true;
            backend.up = false;
            Assert.AreEqual(GestureEvent.Pressed, gesture.Sample(input, 3));
            backend.pressed = backend.down = backend.shift = false;
            backend.up = backend.shiftUp = true;
            Assert.AreEqual(GestureEvent.Tapped, gesture.Sample(input, 3.1));
        }

        [Test]
        public void HoldThresholdIsInclusiveAndFiresOnlyOnce()
        {
            var backend = new Backend { down = true, pressed = true };
            using var input = new InputService(backend, null);
            var gesture = new InputGesture("Jump", holdSeconds: 0.5f);
            Assert.AreEqual(GestureEvent.Pressed, gesture.Sample(input, 1));
            backend.down = false;
            Assert.AreEqual(GestureEvent.None, gesture.Sample(input, 1.49));
            Assert.AreEqual(GestureEvent.HoldStarted, gesture.Sample(input, 1.5));
            Assert.IsTrue(gesture.IsHolding);
            Assert.AreEqual(GestureEvent.None, gesture.Sample(input, 1.6));
            backend.pressed = false;
            backend.up = true;
            Assert.AreEqual(GestureEvent.HoldReleased, gesture.Sample(input, 2));
            Assert.IsFalse(gesture.IsHolding);
        }

        [Test]
        public void BlockedPressCannotTurnIntoATapOrHold()
        {
            var backend = new Backend { down = true, pressed = true };
            using var input = new InputService(backend, null);
            var gesture = new InputGesture("Jump");
            gesture.Sample(input, 0);
            backend.down = false;
            using (input.PushContext(InputContexts.UI))
                Assert.AreEqual(GestureEvent.Canceled, gesture.Sample(input, 0.2));
            Assert.AreEqual(GestureEvent.None, gesture.Sample(input, 2));
            backend.pressed = false;
            backend.up = true;
            Assert.AreEqual(GestureEvent.None, gesture.Sample(input, 3));
        }

        [UnityTest]
        public IEnumerator TouchButtonKeepsShortTapWhenEventSystemRunsAfterGameplay()
        {
            using var input = new InputService(new Backend(), null);
            using var button = input.CreateVirtualControl("Jump");
            Assert.IsFalse(input.GetButtonDown("Jump"));
            button.SetValue(1f);
            button.SetValue(0f);
            yield return null;
            Assert.IsTrue(input.GetButtonDown("Jump"));
            Assert.IsTrue(input.GetButtonDown("Jump"));
            Assert.IsTrue(input.GetButtonUp("Jump"));
            Assert.IsFalse(input.GetButton("Jump"));
            Assert.AreEqual(GestureEvent.Tapped, new InputGesture("Jump").Sample(input, 2));
            yield return null;
            Assert.IsFalse(input.GetButtonUp("Jump"));
            Assert.IsFalse(input.GetButtonDown("Jump"));
            button.SetValue(1f);
            button.SetValue(0f);
            yield return null;
            yield return null;
            Assert.IsFalse(input.GetButtonDown("Jump"), "未读取的触点边沿不应跨多帧重播");
            Assert.IsFalse(input.GetButtonUp("Jump"));
        }

        [Test]
        public void VirtualInputIsScopedAndDropsBlockedValues()
        {
            using var time = new GameTimeService();
            using var input = new InputService(new Backend(), time);
            using var other = new InputService(new Backend(), null);
            using var stick = input.CreateVirtualControl("MoveVertical");
            stick.SetValue(-3f);
            Assert.AreEqual(-1f, input.GetAxis("MoveVertical"));
            Assert.AreEqual(0f, other.GetAxis("MoveVertical"));
            using (time.Pause())
            {
                Assert.AreEqual(0f, input.GetAxis("MoveVertical"));
                stick.SetValue(1f);
            }
            Assert.AreEqual(0f, input.GetAxis("MoveVertical"));
            using (input.PushContext(InputContexts.UI)) stick.SetValue(1f);
            Assert.AreEqual(0f, input.GetAxis("MoveVertical"));
            using (input.PushContext(InputContexts.UI))
            {
                using (input.PushContext(InputContexts.Gameplay))
                {
                    stick.SetValue(1f);
                    Assert.AreEqual(1f, input.GetAxis("MoveVertical"));
                }
            }
            Assert.AreEqual(0f, input.GetAxis("MoveVertical"));
            input.Dispose();
            Assert.DoesNotThrow(() => stick.SetValue(1f));
        }

        [Test]
        public void TouchControlTracksOnlyOwnerAndClearsOnDisable()
        {
            using var input = new InputService(new Backend(), null);
            var panel = new GameObject("pad", typeof(RectTransform));
            try
            {
                var control = panel.AddComponent<VirtualInputControl>();
                control.SetInput(input);
                var touch = new PointerEventData(null) { pointerId = 4 };
                control.OnPointerDown(touch);
                control.OnPointerUp(new PointerEventData(null) { pointerId = 5 });
                Assert.IsTrue(input.GetButton("Jump"));
                control.enabled = false;
                Assert.IsFalse(input.GetButton("Jump"));
                input.Dispose();
                control.enabled = true;
                control.OnPointerDown(touch);
                Assert.IsFalse(input.GetButton("Jump"));
            }
            finally { UnityEngine.Object.DestroyImmediate(panel); }
        }

        [Test]
        public void VirtualJoystickClampsDiagonalAndRecentersOnFocusLoss()
        {
            using var input = new InputService(new Backend(), null);
            var panel = new GameObject("pad", typeof(RectTransform));
            try
            {
                var control = panel.AddComponent<VirtualInputControl>();
                control.joystick = true;
                control.SetInput(input);
                control.OnPointerDown(new PointerEventData(null) { pointerId = 2, position = new Vector2(100, 100) });
                Assert.AreEqual(0.7071f, input.GetAxis("MoveHorizontal"), 0.001f);
                Assert.AreEqual(0.7071f, input.GetAxis("MoveVertical"), 0.001f);
                panel.SendMessage("OnApplicationFocus", false);
                Assert.AreEqual(0f, input.GetAxis("MoveHorizontal"));
                Assert.AreEqual(0f, input.GetAxis("MoveVertical"));
            }
            finally { UnityEngine.Object.DestroyImmediate(panel); }
        }

#if ENABLE_INPUT_SYSTEM
        [Test]
        public void SelectingDeviceIsolatesAxesButtonsAndCaptureAcrossHotplug()
        {
            Pad first = null, second = null;
            int changes = 0;
            using var subscription = InputSystemBackend.WatchGamepads((id, connected) => changes++);
            try
            {
                first = Devices.AddDevice<Pad>();
                second = Devices.AddDevice<Pad>();
                Assert.AreEqual(2, changes);
                CollectionAssert.Contains(InputSystemBackend.GetGamepadIds(), first.deviceId);
                var left = new InputSystemBackend { SelectedGamepadId = first.deviceId, GamepadOnly = true };
                var right = new InputSystemBackend { SelectedGamepadId = second.deviceId, GamepadOnly = true };
                if (!first.enabled) Devices.EnableDevice(first);
                if (!second.enabled) Devices.EnableDevice(second);
                Assert.IsTrue(first.enabled && second.enabled, "模拟手柄必须在当前 PlayMode 环境启用");
                Assert.AreSame(first, Devices.GetDeviceById(first.deviceId));
                Assert.AreSame(second, Devices.GetDeviceById(second.deviceId));
                InputState.Change(first, new GamepadState { leftStick = Vector2.right }.WithButton(GamepadButton.South),
                    InputUpdateType.Dynamic);
                InputState.Change(second, new GamepadState { leftStick = Vector2.left }.WithButton(GamepadButton.East),
                    InputUpdateType.Dynamic);
                Assert.AreEqual(1f, first.leftStick.x.ReadValue(), "第一设备的左摇杆状态未写入");
                Assert.AreEqual(-1f, second.leftStick.x.ReadValue(), "第二设备的左摇杆状态未写入");
                Assert.IsTrue(first.buttonSouth.isPressed && second.buttonEast.wasPressedThisFrame,
                    "两台设备必须分别收到 South、East 按钮状态");
                Assert.AreEqual(1f, left.Axis("Horizontal"));
                Assert.AreEqual(-1f, right.Axis("Horizontal"));
                Assert.AreEqual(0f, right.Axis("Mouse X"));
                Assert.IsFalse(right.Held(KeyCode.A));
                Assert.IsTrue(left.Held(KeyCode.JoystickButton0));
                Assert.IsFalse(right.Held(KeyCode.JoystickButton0));
                Assert.IsTrue(right.TryCaptureKey(out var button));
                Assert.AreEqual(KeyCode.JoystickButton1, button);
                Devices.RemoveDevice(first);
                Assert.AreEqual(3, changes);
                Assert.IsFalse(left.Held(KeyCode.JoystickButton1));
                Assert.AreEqual(0f, left.Axis("Horizontal"));
                subscription.Dispose();
                Devices.RemoveDevice(second);
                Assert.AreEqual(3, changes);
            }
            finally
            {
                if (first != null && first.added) Devices.RemoveDevice(first);
                if (second != null && second.added) Devices.RemoveDevice(second);
            }
        }
#endif
    }
}
