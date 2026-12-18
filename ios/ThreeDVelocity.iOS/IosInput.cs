/* This source is provided under the GNU AGPLv3 license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Original game copyright (C) Munawar Bijani.
* iOS and iPadOS input backend added 2026: game controllers through Apple's GameController framework.
* The stick, trigger and button layout follows the SDL gamepad of the Mac and Linux builds
* (SdlGamepad.cs), so both feel the same. Touch gestures plug in later through the virtual keys.
*/
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using GameController;

namespace TDV.iOS
{
	/// <summary>
	/// Keyboard and controller input for iPhone and iPad. Controllers (Xbox, PlayStation, Switch Pro, MFi)
	/// come from GameController. There is no keyboard window on iOS, so the keyboard here holds "virtual keys"
	/// that other parts of the app (touch gestures, a hardware keyboard) press and release.
	/// </summary>
	public sealed class IosInputBackend : IInputBackend
	{
		private readonly object keyLock = new object();
		private readonly HashSet<Key> held = new HashSet<Key>();

		public void InitializeKeyboard(IntPtr windowHandle)
		{
			// Controllers can connect while the game runs; ask for wireless ones to be found.
			GCController.StartWirelessControllerDiscovery(null);
		}

		public bool TryAcquireKeyboard()
		{
			return true;
		}

		public void ReleaseKeyboard()
		{
		}

		public bool TryPollKeyboard()
		{
			return true;
		}

		/// <summary>Presses or releases a key for the game, as if it were on a keyboard.</summary>
		public void SetVirtualKey(Key key, bool down)
		{
			lock (keyLock) {
				if (down)
					held.Add(key);
				else
					held.Remove(key);
			}
		}

		public bool IsPressed(Key key)
		{
			lock (keyLock)
				return held.Contains(key);
		}

		public IReadOnlyList<Key> PressedKeys
		{
			get
			{
				lock (keyLock)
					return held.ToList();
			}
		}

		public IReadOnlyList<GameControllerInfo> GetGameControllers()
		{
			var list = new List<GameControllerInfo>();
			var controllers = GCController.Controllers;
			for (int i = 0; i < controllers.Length; i++) {
				if (controllers[i].ExtendedGamepad == null)
					continue;
				list.Add(new GameControllerInfo(IdOf(controllers[i], i), NameOf(controllers[i]), true));
			}
			return list;
		}

		public IJoystickDevice OpenJoystick(IntPtr windowHandle, Guid id)
		{
			var controllers = GCController.Controllers;
			for (int i = 0; i < controllers.Length; i++)
				if (controllers[i].ExtendedGamepad != null && IdOf(controllers[i], i) == id)
					return new IosGamepad(controllers[i], id);
			throw new InvalidOperationException("The controller is no longer connected.");
		}

		public void Dispose()
		{
		}

		internal static string NameOf(GCController c)
		{
			string name = c.VendorName;
			if (string.IsNullOrEmpty(name))
				name = c.ProductCategory;
			return string.IsNullOrEmpty(name) ? "Game controller" : name;
		}

		// A steady id for the same controller model in the same position, as the game remembers its choice by id.
		internal static Guid IdOf(GCController c, int index)
		{
			string text = (c.ProductCategory ?? "") + "|" + (c.VendorName ?? "") + "|" + index;
			using (var md5 = MD5.Create())
				return new Guid(md5.ComputeHash(Encoding.UTF8.GetBytes(text)));
		}
	}

	/// <summary>One game controller, read in the same shape as the SDL gamepad on the other platforms.</summary>
	internal sealed class IosGamepad : IJoystickDevice
	{
		private const int ButtonCount = 26;
		private const int dpadUp = 11, dpadDown = 12, dpadLeft = 13, dpadRight = 14;
		private const double stickDeadZone = 0.15;
		private const double triggerDeadZone = 0.05;
		private const double throttleSeconds = 2.5;

		private readonly GCController controller;
		private readonly Guid id;
		private readonly Stopwatch clock = Stopwatch.StartNew();
		private double lastRead;
		private double throttle;
		private int sliderMin = 0, sliderMax = 11, zMin = 0, zMax = 11;

		public IosGamepad(GCController controller, Guid id)
		{
			this.controller = controller;
			this.id = id;
		}

		public bool IsGamepad
		{
			get { return true; }
		}

		public bool HasSlider
		{
			get { return true; }
		}

		public bool HasZAxis
		{
			get { return false; }
		}

		// Rumble comes in a later step.
		public int ForceFeedbackAxes
		{
			get { return 0; }
		}

		public void Poll()
		{
		}

		private static double stick(double v)
		{
			v = Math.Max(-1.0, Math.Min(1.0, v));
			double a = Math.Abs(v);
			if (a < stickDeadZone)
				return 0;
			return Math.Sign(v) * (a - stickDeadZone) / (1 - stickDeadZone);
		}

		private static double trigger(double v)
		{
			v = Math.Max(0.0, Math.Min(1.0, v));
			return v < triggerDeadZone ? 0 : (v - triggerDeadZone) / (1 - triggerDeadZone);
		}

		private static int scale(double v, int min, int max)
		{
			return (int)Math.Round(min + (v + 1) / 2 * (max - min));
		}

		public JoystickReading Read()
		{
			var r = new JoystickReading();
			r.Buttons = new bool[128];
			r.PointOfViewControllers = new int[] { -1, -1, -1, -1 };
			double now = clock.Elapsed.TotalSeconds;
			double dt = Math.Min(0.1, now - lastRead);
			lastRead = now;
			GCExtendedGamepad pad = controller.ExtendedGamepad;
			if (pad != null) {
				r.X = scale(stick(pad.LeftThumbstick.XAxis.Value), -5, 5);
				// GameController reports up as positive; the game (like SDL) wants down as positive.
				r.Y = scale(stick(-pad.LeftThumbstick.YAxis.Value), -9, 9);
				r.RotationZ = scale(stick(pad.RightThumbstick.XAxis.Value), -5, 5);
				throttle = Math.Max(0.0, Math.Min(1.0, throttle + (trigger(pad.RightTrigger.Value) - trigger(pad.LeftTrigger.Value)) * dt / throttleSeconds));
				// Button numbers follow SDL's standard gamepad: face buttons, back, guide, start, stick clicks, bumpers.
				r.Buttons[0] = pad.ButtonA.IsPressed;
				r.Buttons[1] = pad.ButtonB.IsPressed;
				r.Buttons[2] = pad.ButtonX.IsPressed;
				r.Buttons[3] = pad.ButtonY.IsPressed;
				r.Buttons[4] = pad.ButtonOptions != null && pad.ButtonOptions.IsPressed;
				r.Buttons[5] = pad.ButtonHome != null && pad.ButtonHome.IsPressed;
				r.Buttons[6] = pad.ButtonMenu.IsPressed;
				r.Buttons[7] = pad.LeftThumbstickButton != null && pad.LeftThumbstickButton.IsPressed;
				r.Buttons[8] = pad.RightThumbstickButton != null && pad.RightThumbstickButton.IsPressed;
				r.Buttons[9] = pad.LeftShoulder.IsPressed;
				r.Buttons[10] = pad.RightShoulder.IsPressed;
				r.PointOfViewControllers[0] = dpad(pad.DPad.Up.IsPressed, pad.DPad.Right.IsPressed, pad.DPad.Down.IsPressed, pad.DPad.Left.IsPressed);
			}
			// The game reverses the slider (DirectInput sliders read their minimum when pushed forward).
			r.Sliders = new int[] { sliderMax - (int)Math.Round(throttle * (sliderMax - sliderMin)), 0 };
			r.Z = 0;
			return r;
		}

		private static int dpad(bool up, bool right, bool down, bool left)
		{
			if (up && right) return 4500;
			if (right && down) return 13500;
			if (down && left) return 22500;
			if (left && up) return 31500;
			if (up) return 0;
			if (right) return 9000;
			if (down) return 18000;
			if (left) return 27000;
			return -1;
		}

		public string GetButtonName(int button)
		{
			string category = (controller.ProductCategory ?? "").ToLowerInvariant();
			bool playStation = category.Contains("dualshock") || category.Contains("dualsense");
			switch (button) {
				case 0: return playStation ? "Cross" : "A";
				case 1: return playStation ? "Circle" : "B";
				case 2: return playStation ? "Square" : "X";
				case 3: return playStation ? "Triangle" : "Y";
				case 4: return playStation ? "Create" : "View";
				case 5: return playStation ? "PS button" : "Xbox button";
				case 6: return playStation ? "Options" : "Menu";
				case 7: return playStation ? "L3" : "Left stick click";
				case 8: return playStation ? "R3" : "Right stick click";
				case 9: return playStation ? "L1" : "Left bumper";
				case 10: return playStation ? "R1" : "Right bumper";
				case dpadUp: return "D-pad up";
				case dpadDown: return "D-pad down";
				case dpadLeft: return "D-pad left";
				case dpadRight: return "D-pad right";
				default: return "Button " + (button + 1);
			}
		}

		public void GetSliderRange(out int minimum, out int maximum)
		{
			minimum = sliderMin;
			maximum = sliderMax;
		}

		public void SetSliderRange(int minimum, int maximum)
		{
			sliderMin = minimum;
			sliderMax = maximum;
			throttle = 0;
		}

		public void GetZRange(out int minimum, out int maximum)
		{
			minimum = zMin;
			maximum = zMax;
		}

		public void SetZRange(int minimum, int maximum)
		{
			zMin = minimum;
			zMax = maximum;
		}

		public bool InitializeForceFeedback()
		{
			return false;
		}

		public void StartEffect(ForceFeedbackEffect effect)
		{
		}

		public void StopEffect(ForceFeedbackEffect effect)
		{
		}

		public void StopEffectQuietly(ForceFeedbackEffect effect, bool unload)
		{
		}

		public void Unacquire()
		{
		}

		public void Dispose()
		{
		}
	}
}
