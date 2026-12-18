/* This source is provided under the GNU AGPLv3 license; see the LICENSE file in the repository root.
* Original game copyright (C) Munawar Bijani. iOS and iPadOS touch controls added 2026.
*/
using System;
using System.Threading.Tasks;
using BPCSharedComponent.Input;
using BPCSharedComponent.Platform;
using CoreGraphics;
using UIKit;

namespace TDV.iOS
{
	/// <summary>
	/// The touch controls. The whole screen is one surface that takes gestures anywhere, nothing to find by sight.
	/// VoiceOver can stay on: the surface asks for direct touch, so VoiceOver passes the gestures to the game.
	/// Each gesture presses the keys the game already uses on a keyboard, through the virtual keys.
	///
	/// Two modes, switched by a two-finger double tap and announced by speech:
	/// Menu mode (the start):
	///   swipe right or down: next item (Down).   swipe left or up: previous item (Up).
	///   tap: select (Return).    two-finger swipe left or right: Left or Right (sliders).
	///   two-finger tap or two-finger swipe down: back (Escape).
	/// Flight mode:
	///   one-finger drag: left or right turns, down climbs, up dives, held for as long as the finger is out.
	///   tap: fire.    two-finger tap: level the jet.    two-finger swipe up or down: throttle up or down.
	///   two-finger swipe left or right: barrel roll.    two-finger hold: afterburners.
	///   three-finger tap: lock on.    three-finger swipe left or right: previous or next weapon.
	///   four-finger tap: options menu.
	/// In both modes: three-finger swipe up repeats the last announcement; three-finger swipe down says what keys do.
	/// </summary>
	public sealed class IosTouchView : UIView
	{
		private readonly IosInputBackend input;
		private bool flightMode;
		private int weapon = 1;
		private readonly UIPanGestureRecognizer stick;
		private readonly System.Collections.Generic.List<UIGestureRecognizer> menuOnly = new System.Collections.Generic.List<UIGestureRecognizer>();
		private readonly System.Collections.Generic.List<UIGestureRecognizer> flightOnly = new System.Collections.Generic.List<UIGestureRecognizer>();
		private readonly System.Collections.Generic.HashSet<Key> stickKeys = new System.Collections.Generic.HashSet<Key>();
		private const double dragThreshold = 28;

		public IosTouchView(IosInputBackend input) : base(CGRect.Empty)
		{
			this.input = input;
			BackgroundColor = UIColor.Black;
			// Let VoiceOver hand every touch to the game.
			IsAccessibilityElement = true;
			AccessibilityLabel = "Three-D Velocity game surface";
			AccessibilityHint = "Touch gestures go straight to the game.";
			AccessibilityTraits = UIAccessibilityTrait.AllowsDirectInteraction | UIAccessibilityTrait.Button;
			MultipleTouchEnabled = true;

			// Menus: swipes with one finger.
			menuOnly.Add(Swipe(1, UISwipeGestureRecognizerDirection.Right, () => Tap(Key.Down)));
			menuOnly.Add(Swipe(1, UISwipeGestureRecognizerDirection.Down, () => Tap(Key.Down)));
			menuOnly.Add(Swipe(1, UISwipeGestureRecognizerDirection.Left, () => Tap(Key.Up)));
			menuOnly.Add(Swipe(1, UISwipeGestureRecognizerDirection.Up, () => Tap(Key.Up)));
			menuOnly.Add(TapGesture(1, 1, () => Tap(Key.Return)));
			menuOnly.Add(Swipe(2, UISwipeGestureRecognizerDirection.Left, () => Tap(Key.Left)));
			menuOnly.Add(Swipe(2, UISwipeGestureRecognizerDirection.Right, () => Tap(Key.Right)));
			menuOnly.Add(Swipe(2, UISwipeGestureRecognizerDirection.Down, () => Tap(Key.Escape)));
			menuOnly.Add(TapGesture(2, 1, () => Tap(Key.Escape)));

			// Flight.
			stick = new UIPanGestureRecognizer(OnStick) { MinimumNumberOfTouches = 1, MaximumNumberOfTouches = 1 };
			AddGestureRecognizer(stick);
			flightOnly.Add(stick);
			flightOnly.Add(TapGesture(1, 1, () => Tap(Key.Space)));
			flightOnly.Add(TapGesture(2, 1, () => Tap(Key.Home)));
			flightOnly.Add(Swipe(2, UISwipeGestureRecognizerDirection.Up, () => Tap(Key.Up)));
			flightOnly.Add(Swipe(2, UISwipeGestureRecognizerDirection.Down, () => Tap(Key.Down)));
			flightOnly.Add(Swipe(2, UISwipeGestureRecognizerDirection.Left, () => Tap(Key.LeftAlt, Key.Left)));
			flightOnly.Add(Swipe(2, UISwipeGestureRecognizerDirection.Right, () => Tap(Key.LeftAlt, Key.Right)));
			var afterburner = new UILongPressGestureRecognizer(g => {
				if (g.State == UIGestureRecognizerState.Began)
					input.SetVirtualKey(Key.A, true);
				else if (g.State == UIGestureRecognizerState.Ended || g.State == UIGestureRecognizerState.Cancelled || g.State == UIGestureRecognizerState.Failed)
					input.SetVirtualKey(Key.A, false);
			}) { NumberOfTouchesRequired = 2, MinimumPressDuration = 0.35 };
			AddGestureRecognizer(afterburner);
			flightOnly.Add(afterburner);
			flightOnly.Add(TapGesture(3, 1, () => Tap(Key.L)));
			flightOnly.Add(Swipe(3, UISwipeGestureRecognizerDirection.Right, () => SwitchWeapon(1)));
			flightOnly.Add(Swipe(3, UISwipeGestureRecognizerDirection.Left, () => SwitchWeapon(-1)));
			flightOnly.Add(TapGesture(4, 1, () => Tap(Key.O)));

			// Both modes.
			Swipe(3, UISwipeGestureRecognizerDirection.Up, () => Tap(Key.Back));
			Swipe(3, UISwipeGestureRecognizerDirection.Down, () => Tap(Key.H));
			TapGesture(2, 2, ToggleMode);

			SetMode(false, false);
		}

		private UIGestureRecognizer Swipe(int fingers, UISwipeGestureRecognizerDirection direction, Action action)
		{
			var g = new UISwipeGestureRecognizer(_ => action()) { NumberOfTouchesRequired = (nuint)fingers, Direction = direction };
			AddGestureRecognizer(g);
			return g;
		}

		private UIGestureRecognizer TapGesture(int fingers, int taps, Action action)
		{
			var g = new UITapGestureRecognizer(_ => action()) { NumberOfTouchesRequired = (nuint)fingers, NumberOfTapsRequired = (nuint)taps };
			AddGestureRecognizer(g);
			return g;
		}

		private void ToggleMode()
		{
			SetMode(!flightMode, true);
		}

		private void SetMode(bool flight, bool announce)
		{
			flightMode = flight;
			foreach (var g in menuOnly)
				g.Enabled = !flight;
			foreach (var g in flightOnly)
				g.Enabled = flight;
			ReleaseStick();
			if (announce)
				PlatformServices.Speech.SpeakThroughScreenReader(flight ? "Flight touch controls" : "Menu touch controls", true);
		}

		private void SwitchWeapon(int step)
		{
			weapon += step;
			if (weapon > 5) weapon = 1;
			if (weapon < 1) weapon = 5;
			Key[] keys = { Key.D1, Key.D2, Key.D3, Key.D4, Key.D5 };
			Tap(keys[weapon - 1]);
		}

		// Presses keys for a moment, as a quick keystroke the game's polling will see.
		private void Tap(params Key[] keys)
		{
			foreach (Key k in keys)
				input.SetVirtualKey(k, true);
			Task.Delay(90).ContinueWith(_ => {
				foreach (Key k in keys)
					input.SetVirtualKey(k, false);
			});
		}

		private void OnStick(UIPanGestureRecognizer g)
		{
			if (g.State == UIGestureRecognizerState.Ended || g.State == UIGestureRecognizerState.Cancelled || g.State == UIGestureRecognizerState.Failed) {
				ReleaseStick();
				return;
			}
			CGPoint t = g.TranslationInView(this);
			Hold(Key.Left, t.X < -dragThreshold);
			Hold(Key.Right, t.X > dragThreshold);
			Hold(Key.PageDown, t.Y > dragThreshold);   // pull back: climb
			Hold(Key.PageUp, t.Y < -dragThreshold);    // push forward: dive
		}

		private void Hold(Key key, bool down)
		{
			input.SetVirtualKey(key, down);
			if (down)
				stickKeys.Add(key);
			else
				stickKeys.Remove(key);
		}

		private void ReleaseStick()
		{
			foreach (Key k in new System.Collections.Generic.List<Key>(stickKeys))
				input.SetVirtualKey(k, false);
			stickKeys.Clear();
		}
	}

	/// <summary>The screen: nothing but the touch surface.</summary>
	public sealed class IosGameController : UIViewController
	{
		public override void LoadView()
		{
			View = new IosTouchView(IosPlatform.InputOrNew());
		}

		public override bool PrefersStatusBarHidden()
		{
			return true;
		}

		public override bool PrefersHomeIndicatorAutoHidden
		{
			get { return true; }
		}
	}
}
