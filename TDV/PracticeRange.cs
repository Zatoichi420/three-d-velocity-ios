/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;

namespace TDV
{
	/// <summary>
	/// The practice range: an offline death match against a few slow target jets that fly the circuit and never
	/// lock on or fire, for practising locking on and shooting before facing real computer pilots.
	/// The rules here are kept free of game state so the tests can check them.
	/// </summary>
	public static class PracticeRange
	{
		/// <summary>How many target jets fly on the range.</summary>
		public const int TargetCount = 3;

		/// <summary>The speed the targets cruise at, in mph: well above stalling, well below a fighter's usual speed.</summary>
		public const float CruiseSpeed = 350f;

		/// <summary>How far either side of the cruise speed the targets let their speed drift before touching the throttle.</summary>
		public const float SpeedBand = 25f;

		/// <summary>The targets climb until this many feet above the hard deck, then hold their height.</summary>
		public const float HeightAboveDeck = 3000f;

		/// <summary>When the range was started (Environment.TickCount64), for the time spoken at the end.</summary>
		public static long startedAtMs;

		/// <summary>
		/// What a target does with its throttle: +1 to push it up, -1 to pull it back, 0 to leave it.
		/// </summary>
		public static int throttleChange(float speed)
		{
			if (speed < CruiseSpeed - SpeedBand)
				return 1;
			if (speed > CruiseSpeed + SpeedBand)
				return -1;
			return 0;
		}

		/// <summary>True if a target at this height, in feet, should keep climbing.</summary>
		public static bool shouldClimb(float altitude, float hardDeck)
		{
			return altitude < hardDeck + HeightAboveDeck;
		}

		/// <summary>What the game says as the range starts.</summary>
		/// <param name="lockKey">The key that locks on, such as "L".</param>
		/// <param name="fireKey">The key that fires, such as "Space".</param>
		/// <param name="helpKey">The key help key, such as "H", or null if it has no key.</param>
		public static String introduction(String lockKey, String fireKey, String helpKey)
		{
			String s = $"Practice range. {TargetCount} slow target jets are flying the circuit. They won't lock on or fire at you, "
				+ "and they stay above the hard deck. Take off, climb, then lock on";
			if (lockKey != null)
				s += $" with {lockKey}";
			s += " and fire";
			if (fireKey != null)
				s += $" with {fireKey}";
			s += ". The range is clear when every target is down.";
			if (helpKey != null)
				s += $" Press {helpKey} at any time to hear what your last keys did.";
			return s;
		}

		/// <summary>What the game says when the range ends.</summary>
		/// <param name="targetsHit">How many targets were shot down.</param>
		/// <param name="elapsed">How long the flight took.</param>
		/// <param name="playerDown">True if the player's own jet was lost.</param>
		public static String summary(int targetsHit, TimeSpan elapsed, bool playerDown)
		{
			String targets = targetsHit == 1 ? "1 target" : targetsHit + " targets";
			String time = spokenTime(elapsed);
			if (playerDown)
				return $"Practice over. Your jet went down. You hit {targets} of {TargetCount} in {time}.";
			if (targetsHit >= TargetCount)
				return $"Range clear! You shot down all {TargetCount} targets in {time}. Start a new game to fly the range again, or choose another mode under Mode selection.";
			return $"Practice over. You hit {targets} of {TargetCount} in {time}.";
		}

		/// <summary>A duration as said aloud, such as "2 minutes 5 seconds".</summary>
		public static String spokenTime(TimeSpan t)
		{
			int minutes = (int)t.TotalMinutes;
			int seconds = t.Seconds;
			if (minutes == 0)
				return seconds == 1 ? "1 second" : seconds + " seconds";
			String m = minutes == 1 ? "1 minute" : minutes + " minutes";
			if (seconds == 0)
				return m;
			return m + " " + (seconds == 1 ? "1 second" : seconds + " seconds");
		}
	}
}
