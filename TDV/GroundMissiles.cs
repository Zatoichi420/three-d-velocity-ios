/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
/* New file (2026, forum report: instant missile hits in strike missions).
* Under the story and strike mission rules a missile that follows its target used to jump to the target's height
* every tick. For a missile fired from the ground at a jet that meant it was always at the jet's height, so a
* radar or tower the jet flew over hit it at once and changing height never helped. Missiles from the ground
* now climb (or dive) toward the jet at a limited rate, and ground sites only fire when a missile could get up
* to the jet before reaching it.
*/
using System;

namespace TDV
{
	public static class GroundMissiles
	{
		/// <summary>How fast a missile fired from the ground climbs or dives toward a jet, in feet per second.</summary>
		public const float ClimbFeetPerSecond = 3000f;

		/// <summary>
		/// The height a ground-launched missile at z (feet) reaches after the given seconds while chasing a target
		/// at targetZ. It never goes past the target's height.
		/// </summary>
		public static float climbToward(float z, float targetZ, float seconds)
		{
			float step = ClimbFeetPerSecond * Math.Max(0f, seconds);
			if (Math.Abs(targetZ - z) <= step)
				return targetZ;
			return z + Math.Sign(targetZ - z) * step;
		}

		/// <summary>
		/// True if a missile fired from the ground at missileMph can climb heightFeet before it has flown
		/// horizontalMiles, so firing could hit. A jet nearly overhead is out of reach: the missile would pass
		/// underneath it.
		/// </summary>
		public static bool canReach(float horizontalMiles, float heightFeet, float missileMph)
		{
			float climbSeconds = Math.Abs(heightFeet) / ClimbFeetPerSecond;
			float milesWhileClimbing = missileMph / 3600f * climbSeconds;
			return horizontalMiles >= milesWhileClimbing;
		}

		/// <summary>True if this weapon was fired from the ground (a tower, radar, ship...) at a jet.</summary>
		public static bool firedFromGroundAt(Projector creator, Projector target)
		{
			return creator != null && !(creator is Aircraft) && target is Aircraft;
		}
	}
}
