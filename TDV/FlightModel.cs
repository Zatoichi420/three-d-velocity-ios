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
	/// The math behind the "Realistic flight" option: a point-mass model of a generic twin-engine
	/// fighter, roughly F-15 sized. Thrust, drag, gravity, lift and air density all act on the jet, so
	/// climbs and hard turns cost speed, dives gain it, the top speed depends on altitude, and a heavy
	/// jet stalls at a higher speed than a light one.
	/// This class only does math (no game state), so the tests can run it on its own.
	/// Units follow the game: speeds in miles per hour, altitude in feet, weights in pounds.
	/// </summary>
	public static class FlightModel
	{
		/// <summary>Standard gravity, feet per second squared.</summary>
		public const float Gravity = 32.174f;

		/// <summary>Realistic flight: seconds a missile's rocket motor burns, then it coasts and slows.</summary>
		public const float MissileMotorBurnSeconds = 5f;
		/// <summary>Realistic flight: below this speed (mph) a coasting missile can no longer catch a jet, so it is spent.</summary>
		public const float MissileSpentSpeed = 500f;
		/// <summary>Realistic flight: the longest a missile flies, whatever its speed.</summary>
		public const float MissileMaxFlightSeconds = 40f;

		/// <summary>
		/// Realistic flight: a missile's speed after one tick. It keeps its speed while the motor burns, then drag
		/// slows it by about 8 percent a second.
		/// </summary>
		public static float missileSpeed(float speed, float flightSeconds, float dt)
		{
			return flightSeconds > MissileMotorBurnSeconds ? speed * (1f - 0.08f * dt) : speed;
		}

		/// <summary>
		/// Realistic flight: true once a missile that hasn't hit anything is spent: its motor has burned out and it
		/// has slowed too much to catch a jet, or it has flown for <see cref="MissileMaxFlightSeconds"/>. Without this,
		/// a missile that missed slowed for ever and never reached the 15 miles that end it in classic flight, so it
		/// (and its sound) went on for the rest of the game.
		/// </summary>
		public static bool missileSpent(float speed, float flightSeconds)
		{
			return flightSeconds >= MissileMaxFlightSeconds
				|| flightSeconds > MissileMotorBurnSeconds && speed < MissileSpentSpeed;
		}
		/// <summary>Miles per hour to feet per second.</summary>
		public const float MphToFps = 5280f / 3600f;
		/// <summary>Weight of the jet with no fuel or weapons, pounds.</summary>
		public const float EmptyWeight = 31700f;
		/// <summary>Wing area, square feet.</summary>
		public const float WingArea = 608f;
		/// <summary>Highest lift coefficient with the gear up (clean wing).</summary>
		public const float MaxLiftClean = 1.6f;
		/// <summary>Highest lift coefficient with the gear and flaps down.</summary>
		public const float MaxLiftGearDown = 2.0f;
		/// <summary>The most g the pilot and airframe are allowed to pull.</summary>
		public const float MaxG = 9f;
		/// <summary>Both engines at full power without afterburner, sea level, pounds of thrust.</summary>
		public const float MilitaryThrust = 29200f;
		/// <summary>Both engines in full afterburner, sea level, pounds of thrust.</summary>
		public const float AfterburnerThrust = 47500f;
		/// <summary>Seconds for the afterburners to reach full thrust after they light.</summary>
		public const float AfterburnerSpoolSeconds = 2f;
		/// <summary>Extra drag coefficient from the lowered landing gear.</summary>
		public const float GearDrag = 0.02f;
		/// <summary>Extra drag coefficient from the open speed brake.</summary>
		public const float SpeedBrakeDrag = 0.08f;
		/// <summary>The game's afterburner tops out here, so this is the highest throttle "engine speed".</summary>
		public const float MilitaryEngineSpeed = 800f;
		public const float IdleEngineSpeed = 30f;

		private const float SeaLevelDensity = 0.0023769f; // slugs per cubic foot
		private const float TropopauseFeet = 36089f;

		/// <summary>
		/// Air density at an altitude divided by the density at sea level (International Standard Atmosphere).
		/// </summary>
		public static float densityRatio(float altitudeFeet)
		{
			float h = Math.Max(0f, altitudeFeet);
			if (h <= TropopauseFeet)
				return (float)Math.Pow(1.0 - 6.8756e-6 * h, 4.2559);
			return 0.29708f * (float)Math.Exp(-(h - TropopauseFeet) / 20806.0);
		}

		/// <summary>The speed of sound at an altitude, in miles per hour.</summary>
		public static float speedOfSound(float altitudeFeet)
		{
			float h = Math.Min(Math.Max(0f, altitudeFeet), TropopauseFeet);
			double kelvin = 288.15 - 0.0019812 * h;
			return (float)(Math.Sqrt(1.4 * 287.05 * kelvin) * 2.23694); // m/s to mph
		}

		public static float mach(float mph, float altitudeFeet)
		{
			return mph / speedOfSound(altitudeFeet);
		}

		/// <summary>The drag of the airframe with no lift, which rises sharply as the jet nears the speed of sound.</summary>
		public static float zeroLiftDrag(float mach)
		{
			if (mach <= 0.85f)
				return 0.022f;
			if (mach <= 1.1f)
				return 0.022f + (mach - 0.85f) / 0.25f * 0.026f;
			if (mach <= 2.0f)
				return 0.048f - (mach - 1.1f) / 0.9f * 0.008f;
			return 0.040f;
		}

		/// <summary>How much extra drag lift creates; it grows above the speed of sound.</summary>
		private static float inducedDragFactor(float mach)
		{
			if (mach <= 0.9f)
				return 0.1f;
			if (mach >= 1.3f)
				return 0.2f;
			return 0.1f + (mach - 0.9f) / 0.4f * 0.1f;
		}

		/// <summary>Dynamic pressure (pounds per square foot) at a speed and altitude.</summary>
		public static float dynamicPressure(float mph, float altitudeFeet)
		{
			float v = mph * MphToFps;
			return 0.5f * SeaLevelDensity * densityRatio(altitudeFeet) * v * v;
		}

		/// <summary>
		/// Engine thrust in pounds.
		/// </summary>
		/// <param name="engineSpeed">The throttle setting, expressed as the game's engine speed in mph (idle 30, full power 800).</param>
		/// <param name="afterburnerSeconds">How long the afterburners have been lit, or 0 if they are off.</param>
		/// <param name="enginesOff">True if the engines are off or out of fuel.</param>
		public static float thrust(float engineSpeed, float afterburnerSeconds, bool enginesOff, float mph, float altitudeFeet, Airframe jet = null)
		{
			jet = jet ?? Airframe.Standard;
			if (enginesOff)
				return 0f;
			float m = mach(mph, altitudeFeet);
			float lapse = (float)Math.Pow(densityRatio(altitudeFeet), 0.7);
			float frac = (engineSpeed - IdleEngineSpeed) / (MilitaryEngineSpeed - IdleEngineSpeed);
			frac = Math.Min(1f, Math.Max(0f, frac));
			float dry = jet.MilitaryThrust * (0.05f + 0.95f * frac) * lapse * (1f + 0.15f * m);
			if (afterburnerSeconds <= 0f)
				return dry;
			float spool = Math.Min(1f, afterburnerSeconds / AfterburnerSpoolSeconds);
			float wet = jet.AfterburnerThrust * lapse * (1f + 0.25f * m);
			return dry + (wet - dry) * spool;
		}

		/// <summary>The most g the wing can make at this speed before it stalls, before the pilot's 9 g limit.</summary>
		public static float liftLimitG(float mph, float altitudeFeet, float weight, bool gearDown, Airframe jet = null)
		{
			jet = jet ?? Airframe.Standard;
			float clMax = gearDown ? jet.MaxLiftGearDown : jet.MaxLiftClean;
			return clMax * dynamicPressure(mph, altitudeFeet) * jet.WingArea / weight;
		}

		/// <summary>The g the jet can actually pull: limited by the wing and by the 9 g limit.</summary>
		public static float availableG(float mph, float altitudeFeet, float weight, bool gearDown, Airframe jet = null)
		{
			jet = jet ?? Airframe.Standard;
			return Math.Min(jet.MaxG, liftLimitG(mph, altitudeFeet, weight, gearDown, jet));
		}

		/// <summary>The slowest speed (mph) at which the wing can hold up the jet in level flight.</summary>
		public static float stallSpeed(float altitudeFeet, float weight, bool gearDown, Airframe jet = null)
		{
			jet = jet ?? Airframe.Standard;
			float clMax = gearDown ? jet.MaxLiftGearDown : jet.MaxLiftClean;
			double v = Math.Sqrt(2.0 * weight / (SeaLevelDensity * densityRatio(altitudeFeet) * jet.WingArea * clMax));
			return (float)(v / MphToFps);
		}

		/// <summary>Total drag in pounds when pulling the given g.</summary>
		public static float drag(float mph, float altitudeFeet, float weight, float g, bool gearDown, bool speedBrake, Airframe jet = null)
		{
			jet = jet ?? Airframe.Standard;
			float q = dynamicPressure(mph, altitudeFeet);
			if (q <= 0f)
				return 0f;
			float m = mach(mph, altitudeFeet);
			float cl = g * weight / (q * jet.WingArea);
			// The wing can't make more lift than its maximum, so it can't make more lift-induced drag than that either.
			// Without this limit a jet slowed to a crawl (a racer hit by a cruise missile drops to 0 mph) had thousands of
			// times its own thrust in drag, never picked up speed again and fell all the way to the ground.
			cl = Math.Min(cl, gearDown ? jet.MaxLiftGearDown : jet.MaxLiftClean);
			float cd = zeroLiftDrag(m) + inducedDragFactor(m) * cl * cl;
			if (gearDown)
				cd += GearDrag;
			if (speedBrake)
				cd += SpeedBrakeDrag;
			return q * jet.WingArea * cd;
		}

		/// <summary>
		/// The new airspeed after one time step.
		/// </summary>
		/// <param name="pitchDegrees">Nose angle: positive is climbing, negative is diving.</param>
		/// <param name="g">The g being pulled (1 in level flight, more in a turn).</param>
		public static float step(float mph, float altitudeFeet, float pitchDegrees, float weight, float g,
			float thrustPounds, bool gearDown, bool speedBrake, float seconds, Airframe jet = null)
		{
			float massSlugs = weight / Gravity;
			float d = drag(mph, altitudeFeet, weight, g, gearDown, speedBrake, jet);
			double pitch = pitchDegrees * Math.PI / 180.0;
			float accelFps2 = (thrustPounds - d) / massSlugs - Gravity * (float)Math.Sin(pitch);
			float newMph = mph + accelFps2 * seconds / MphToFps;
			return Math.Max(0f, newMph);
		}

		/// <summary>
		/// The fastest turn the jet can make, in degrees per second, given the g it can pull.
		/// </summary>
		public static float maxTurnRate(float mph, float availableG)
		{
			if (mph <= 0f || availableG <= 1f)
				return 0f;
			double omega = Gravity * Math.Sqrt(availableG * availableG - 1.0) / (mph * MphToFps);
			return (float)(omega * 180.0 / Math.PI);
		}

		/// <summary>The g needed to hold a level turn at a bank angle.</summary>
		public static float gForBank(float bankDegrees)
		{
			double c = Math.Cos(Math.Abs(bankDegrees) * Math.PI / 180.0);
			if (c < 0.01)
				return float.MaxValue;
			return (float)(1.0 / c);
		}

		/// <summary>
		/// Seconds to turn the flight path through 90 degrees (a quarter of a loop) when the wing is pulling
		/// g more than gravity, such as pulling out of a vertical dive.
		/// </summary>
		public static float quarterLoopSeconds(float mph, float g)
		{
			if (g <= 0.1f)
				g = 0.1f;
			float v = Math.Max(mph, 50f) * MphToFps;
			return (float)(Math.PI / 2.0 * v / (Gravity * g));
		}
	}
	/// <summary>
	/// The numbers that make one jet type fly differently from another under "Realistic flight": weight, wing,
	/// lift, g limit and engine thrust. FlightModel's functions take one; leaving it out means Standard, the
	/// original 3D Velocity jet, so everything that doesn't know about jet types flies exactly as before.
	/// </summary>
	public sealed class Airframe
	{
		/// <summary>Weight with no fuel or weapons, pounds.</summary>
		public float EmptyWeight = FlightModel.EmptyWeight;
		/// <summary>How much of the game's fuel and weapon weight this jet really carries, compared with the original jet.
		/// The game counts fuel the same way for every jet, so a small jet scales it down for its weight.</summary>
		public float LoadScale = 1f;
		public float WingArea = FlightModel.WingArea;
		public float MaxLiftClean = FlightModel.MaxLiftClean;
		public float MaxLiftGearDown = FlightModel.MaxLiftGearDown;
		public float MaxG = FlightModel.MaxG;
		/// <summary>Full power without afterburner, sea level, pounds.</summary>
		public float MilitaryThrust = FlightModel.MilitaryThrust;
		/// <summary>Full afterburner, sea level, pounds. The same as MilitaryThrust for a jet without one.</summary>
		public float AfterburnerThrust = FlightModel.AfterburnerThrust;

		/// <summary>The original jet: FlightModel's own constants.</summary>
		public static readonly Airframe Standard = new Airframe();

		/// <summary>Total weight in pounds, from the game's fuel and weapon weight.</summary>
		public float weight(float gameFuelAndWeapons)
		{
			return EmptyWeight + gameFuelAndWeapons * LoadScale;
		}
	}
}
