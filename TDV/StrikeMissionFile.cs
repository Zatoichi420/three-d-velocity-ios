/* This source is provided under the GNU AGPLv3  license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Note that containing works (such as SharpDX) may be available under a different license.
* Copyright (C) Munawar Bijani
*/
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TDV
{
	/// <summary>
	/// A strike mission: a short offline mission built from a plain text file, made only of objects the game
	/// already has sounds for (SAM batteries, guard towers, radar stations, tanks, battleships, choppers,
	/// fighters and the aircraft carrier). Kept free of game state so the tests can read and write missions.
	///
	/// The file is one setting or object per line; lines starting with # are notes:
	/// <code>
	/// name: Coastal SAM sweep
	/// difficulty: 1
	/// goal: destroy
	/// time limit: 0
	/// night: no
	/// briefing: Four SAM batteries guard the coast 20 miles north of the runway...
	/// success: (optional) what is said when the mission is won
	/// failure: (optional) what is said when it is lost
	///
	/// sam: course 0, 20 miles, count 4, spread 2
	/// tank: course 30, 25 miles, patrol 2
	/// carrier: course 45, 15 miles
	/// battleship: course 45, 40 miles, attacks
	/// fighter: course 0, 30 miles, count 2, after 3
	/// </code>
	/// Positions are a course and a distance from the runway, where the player takes off. Course 0 is north
	/// and 90 is east; the sector map covers courses 0 to 90.
	/// </summary>
	public class StrikeMissionSpec
	{
		/// <summary>What the player must do.</summary>
		public enum Goal
		{
			/// <summary>Destroy every enemy, including any that arrive later in waves.</summary>
			destroy,
			/// <summary>Keep the carrier safe: no attacker may come within <see cref="StrikeRules.DefendRadiusMiles"/> of it.</summary>
			defend
		}

		/// <summary>The kinds of object a mission can hold.</summary>
		public enum Kind
		{
			sam,
			tower,
			radar,
			tank,
			battleship,
			chopper,
			fighter,
			carrier
		}

		/// <summary>One line of objects: one object, or a group spread around a point.</summary>
		public class Placement
		{
			public Kind kind;
			/// <summary>Course from the runway, in degrees (0 north, 90 east).</summary>
			public int course;
			/// <summary>Distance from the runway, in miles.</summary>
			public float miles;
			/// <summary>How many objects; more than one are spread in a circle around the point.</summary>
			public int count = 1;
			/// <summary>The radius of the circle a group is spread around, in miles.</summary>
			public float spread;
			/// <summary>Tanks and battleships drive a square this many miles from their start; 0 stays put.</summary>
			public float patrol;
			/// <summary>Tanks and battleships head for the carrier (defend missions).</summary>
			public bool attacks;
			/// <summary>Minutes after take-off when this group arrives; 0 means it is there from the start.</summary>
			public float after;

			public bool isFriendly
			{
				get { return kind == Kind.carrier; }
			}

			public bool isWave
			{
				get { return after > 0f; }
			}
		}

		public String name = "";
		public int difficulty = 1;
		public Goal goal = Goal.destroy;
		/// <summary>Minutes allowed, or 0 for no limit. Destroy: time runs out = lost. Defend: hold out this long = won.</summary>
		public float timeLimit;
		/// <summary>At night the player's radar only picks up objects within <see cref="StrikeRules.NightRadarMiles"/>.</summary>
		public bool night;
		public String briefing = "";
		public String success = "";
		public String failure = "";
		public List<Placement> placements = new List<Placement>();

		/// <summary>Where the file came from, such as "built in" or the file's path. Not saved.</summary>
		public String source = "";

		/// <summary>The most objects a mission may hold, counting every member of every group.</summary>
		public const int MaxObjects = 60;
		/// <summary>The most objects in one group.</summary>
		public const int MaxCount = 12;
		/// <summary>The furthest an object may be from the runway, in miles.</summary>
		public const float MaxMiles = 150f;
		/// <summary>The longest time limit, in minutes.</summary>
		public const float MaxMinutes = 60f;

		/// <summary>Every object a mission holds, counting group members.</summary>
		public int objectCount
		{
			get
			{
				int n = 0;
				foreach (Placement p in placements)
					n += p.count;
				return n;
			}
		}

		/// <summary>How many enemy objects the mission holds, counting group members and waves.</summary>
		public int enemyCount
		{
			get
			{
				int n = 0;
				foreach (Placement p in placements)
					if (!p.isFriendly)
						n += p.count;
				return n;
			}
		}

		public bool hasCarrier
		{
			get
			{
				foreach (Placement p in placements)
					if (p.kind == Kind.carrier)
						return true;
				return false;
			}
		}

		/// <summary>The spoken name of an object kind, such as "SAM battery".</summary>
		public static String kindName(Kind k, bool plural)
		{
			switch (k) {
				case Kind.sam: return plural ? "SAM batteries" : "SAM battery";
				case Kind.tower: return plural ? "guard towers" : "guard tower";
				case Kind.radar: return plural ? "radar stations" : "radar station";
				case Kind.tank: return plural ? "tanks" : "tank";
				case Kind.battleship: return plural ? "battleships" : "battleship";
				case Kind.chopper: return plural ? "choppers" : "chopper";
				case Kind.fighter: return plural ? "fighters" : "fighter";
				case Kind.carrier: return plural ? "aircraft carriers" : "aircraft carrier";
			}
			return k.ToString();
		}

		/// <summary>
		/// Where each member of a group starts, in game miles (x east, y north). One object sits on the point;
		/// a group is spread evenly around a circle of radius <see cref="Placement.spread"/>, starting due north.
		/// </summary>
		public static List<float[]> positions(Placement p)
		{
			List<float[]> list = new List<float[]>();
			float cx = (float)(p.miles * Math.Sin(p.course * Math.PI / 180.0));
			float cy = (float)(p.miles * Math.Cos(p.course * Math.PI / 180.0));
			if (p.count <= 1 || p.spread <= 0f) {
				for (int i = 0; i < Math.Max(1, p.count); i++)
					list.Add(new float[] { cx, cy });
				return list;
			}
			for (int i = 0; i < p.count; i++) {
				double a = 2.0 * Math.PI * i / p.count;
				list.Add(new float[] { cx + (float)(p.spread * Math.Sin(a)), cy + (float)(p.spread * Math.Cos(a)) });
			}
			return list;
		}

		/// <summary>
		/// Reads a mission. Throws <see cref="FormatException"/> naming the line if anything is wrong, so a
		/// mission someone wrote by hand gets a useful message.
		/// </summary>
		public static StrikeMissionSpec parse(String text)
		{
			StrikeMissionSpec m = new StrikeMissionSpec();
			if (text == null)
				throw new FormatException("The mission file is empty.");
			String[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
			for (int n = 0; n < lines.Length; n++) {
				String line = lines[n].Trim();
				if (n == 0 && line.Length > 0 && line[0] == '﻿')
					line = line.Substring(1).Trim();
				if (line.Length == 0 || line.StartsWith("#"))
					continue;
				int colon = line.IndexOf(':');
				if (colon <= 0)
					throw new FormatException($"Line {n + 1}: expected a setting or an object, such as \"name: My mission\" or \"sam: course 0, 20 miles\".");
				String key = line.Substring(0, colon).Trim().ToLowerInvariant();
				String value = line.Substring(colon + 1).Trim();
				try {
					m.readLine(key, value);
				} catch (FormatException e) {
					throw new FormatException($"Line {n + 1}: {e.Message}");
				}
			}
			m.validate();
			return m;
		}

		private void readLine(String key, String value)
		{
			switch (key) {
				case "name":
					name = value;
					return;
				case "difficulty":
					difficulty = Math.Clamp(readInt(value, "difficulty"), 1, 5);
					return;
				case "goal":
					if (!Enum.TryParse(value.Trim().ToLowerInvariant(), out goal) || !Enum.IsDefined(typeof(Goal), goal))
						throw new FormatException("the goal must be destroy or defend.");
					return;
				case "time limit":
					timeLimit = readFloat(value, "time limit");
					if (timeLimit < 0f || timeLimit > MaxMinutes)
						throw new FormatException($"the time limit must be from 0 to {MaxMinutes} minutes.");
					return;
				case "night":
					night = readYesNo(value, "night");
					return;
				case "briefing":
					briefing = value;
					return;
				case "success":
					success = value;
					return;
				case "failure":
					failure = value;
					return;
			}
			Kind kind;
			if (!Enum.TryParse(key, out kind) || !Enum.IsDefined(typeof(Kind), kind))
				throw new FormatException($"\"{key}\" isn't a setting or an object this game knows. Objects are sam, tower, radar, tank, battleship, chopper, fighter and carrier.");
			placements.Add(readPlacement(kind, value));
		}

		private static Placement readPlacement(Kind kind, String value)
		{
			Placement p = new Placement();
			p.kind = kind;
			bool hasCourse = false, hasMiles = false;
			foreach (String raw in value.Split(',')) {
				String part = raw.Trim().ToLowerInvariant();
				if (part.Length == 0)
					continue;
				String[] words = part.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
				if (words.Length == 1 && words[0] == "attacks") {
					p.attacks = true;
					continue;
				}
				if (words.Length != 2)
					throw new FormatException($"\"{raw.Trim()}\" should be two words, such as \"course 30\" or \"20 miles\".");
				if (words[1] == "miles" || words[1] == "mile") {
					p.miles = readFloat(words[0], "distance");
					hasMiles = true;
					continue;
				}
				switch (words[0]) {
					case "course":
						p.course = readInt(words[1], "course");
						if (p.course < 0 || p.course > 359)
							throw new FormatException("a course must be from 0 to 359.");
						hasCourse = true;
						break;
					case "count":
						p.count = readInt(words[1], "count");
						if (p.count < 1 || p.count > MaxCount)
							throw new FormatException($"a count must be from 1 to {MaxCount}.");
						break;
					case "spread":
						p.spread = readFloat(words[1], "spread");
						if (p.spread < 0f || p.spread > 20f)
							throw new FormatException("spread must be from 0 to 20 miles.");
						break;
					case "patrol":
						p.patrol = readFloat(words[1], "patrol");
						if (p.patrol < 0f || p.patrol > 20f)
							throw new FormatException("patrol must be from 0 to 20 miles.");
						break;
					case "after":
						p.after = readFloat(words[1], "after");
						if (p.after < 0f || p.after > MaxMinutes)
							throw new FormatException($"after must be from 0 to {MaxMinutes} minutes.");
						break;
					default:
						throw new FormatException($"\"{raw.Trim()}\" isn't understood. Use course, miles, count, spread, patrol, after or attacks.");
				}
			}
			if (!hasCourse || !hasMiles)
				throw new FormatException("every object needs a course and a distance, such as \"course 30, 20 miles\".");
			if (p.miles < 0f || p.miles > MaxMiles)
				throw new FormatException($"a distance must be from 0 to {MaxMiles} miles.");
			if ((p.patrol > 0f || p.attacks) && kind != Kind.tank && kind != Kind.battleship)
				throw new FormatException("only tanks and battleships can patrol or attack.");
			if (kind == Kind.carrier && (p.isWave || p.count > 1))
				throw new FormatException("there can only be one carrier, there from the start.");
			return p;
		}

		private void validate()
		{
			if (name.Trim().Length == 0)
				throw new FormatException("The mission needs a name, such as \"name: Coastal SAM sweep\".");
			if (enemyCount == 0)
				throw new FormatException("The mission has no enemies to fight.");
			if (objectCount > MaxObjects)
				throw new FormatException($"The mission has {objectCount} objects; the most is {MaxObjects}.");
			int carriers = 0;
			bool attackers = false;
			foreach (Placement p in placements) {
				if (p.kind == Kind.carrier)
					carriers++;
				if (p.attacks)
					attackers = true;
			}
			if (carriers > 1)
				throw new FormatException("There can only be one carrier.");
			if (goal == Goal.defend && carriers == 0)
				throw new FormatException("A defend mission needs a carrier to defend.");
			if (attackers && carriers == 0)
				throw new FormatException("Attackers need a carrier to attack.");
		}

		/// <summary>Writes the mission in the same form <see cref="parse"/> reads.</summary>
		public String toText()
		{
			CultureInfo c = CultureInfo.InvariantCulture;
			StringBuilder s = new StringBuilder();
			s.Append("# Three-D Velocity strike mission. Lines starting with # are notes.\n");
			s.Append("name: ").Append(oneLine(name)).Append('\n');
			s.Append("difficulty: ").Append(difficulty.ToString(c)).Append('\n');
			s.Append("goal: ").Append(goal.ToString()).Append('\n');
			s.Append("time limit: ").Append(timeLimit.ToString(c)).Append('\n');
			s.Append("night: ").Append(night ? "yes" : "no").Append('\n');
			if (briefing.Length > 0)
				s.Append("briefing: ").Append(oneLine(briefing)).Append('\n');
			if (success.Length > 0)
				s.Append("success: ").Append(oneLine(success)).Append('\n');
			if (failure.Length > 0)
				s.Append("failure: ").Append(oneLine(failure)).Append('\n');
			s.Append('\n');
			foreach (Placement p in placements) {
				s.Append(p.kind.ToString()).Append(": course ").Append(p.course.ToString(c))
					.Append(", ").Append(p.miles.ToString(c)).Append(" miles");
				if (p.count > 1)
					s.Append(", count ").Append(p.count.ToString(c));
				if (p.spread > 0f)
					s.Append(", spread ").Append(p.spread.ToString(c));
				if (p.patrol > 0f)
					s.Append(", patrol ").Append(p.patrol.ToString(c));
				if (p.after > 0f)
					s.Append(", after ").Append(p.after.ToString(c));
				if (p.attacks)
					s.Append(", attacks");
				s.Append('\n');
			}
			return s.ToString();
		}

		private static String oneLine(String s)
		{
			return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
		}

		private static int readInt(String s, String what)
		{
			int v;
			if (!Int32.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
				throw new FormatException($"{what} must be a whole number, not \"{s.Trim()}\".");
			return v;
		}

		private static float readFloat(String s, String what)
		{
			float v;
			if (!Single.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || Single.IsNaN(v) || Single.IsInfinity(v))
				throw new FormatException($"{what} must be a number, not \"{s.Trim()}\".");
			return v;
		}

		private static bool readYesNo(String s, String what)
		{
			switch (s.Trim().ToLowerInvariant()) {
				case "yes": case "true": case "on": return true;
				case "no": case "false": case "off": case "": return false;
			}
			throw new FormatException($"{what} must be yes or no.");
		}

		/// <summary>
		/// A file name for a mission, made from its name: letters, digits and dashes, ending in .tdvm.
		/// </summary>
		public static String fileNameFor(String name)
		{
			StringBuilder s = new StringBuilder();
			foreach (char ch in (name ?? "").Trim().ToLowerInvariant()) {
				if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
					s.Append(ch);
				else if (s.Length > 0 && s[s.Length - 1] != '-')
					s.Append('-');
			}
			String f = s.ToString().Trim('-');
			if (f.Length == 0)
				f = "mission";
			if (f.Length > 40)
				f = f.Substring(0, 40).Trim('-');
			return f + ".tdvm";
		}

		/// <summary>The file extension of mission files.</summary>
		public const String Extension = ".tdvm";
	}
}
