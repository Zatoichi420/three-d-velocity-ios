using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using BPCSharedComponent.ExtendedAudio;
using BPCSharedComponent.Platform;
using TDV;
using BPCSharedComponent.VectorCalculation;

// Each check runs the real game code. Anything that used to hang is run on its own thread with a time limit,
// so a regression shows up as a FAIL instead of a test run that never ends.
static class Program
{
	static int failures;
	static string soundRoot;

	static void Check(string what, bool ok, string detail = null)
	{
		if (!ok)
			failures++;
		Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}{(detail == null ? "" : " (" + detail + ")")}");
	}

	/// <summary>Runs the action on its own thread; false if it threw or didn't finish in time.</summary>
	static bool Finishes(Action action, int milliseconds, out string error)
	{
		Exception thrown = null;
		Thread t = new Thread(() =>
		{
			try { action(); }
			catch (Exception e) { thrown = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e; }
		});
		t.IsBackground = true; // A hung check must not keep the test run alive.
		t.Start();
		if (!t.Join(milliseconds)) {
			error = "still running after " + milliseconds + " ms";
			return false;
		}
		if (thrown == null) {
			error = null;
			return true;
		}
		string where = thrown.StackTrace == null ? "" : thrown.StackTrace.Split('\n')[0].Trim();
		error = thrown.GetType().Name + ": " + thrown.Message + " " + where;
		return false;
	}

	static object Call(object target, string method, params object[] args)
	{
		MethodInfo m = null;
		for (Type t = target.GetType(); t != null && m == null; t = t.BaseType)
			foreach (MethodInfo candidate in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				if (candidate.Name == method && candidate.GetParameters().Length == args.Length) {
					m = candidate;
					break;
				}
		if (m == null)
			throw new MissingMethodException(target.GetType().Name, method);
		return m.Invoke(target, args);
	}

	static void SetField(object target, string field, object value)
	{
		for (Type t = target.GetType(); t != null; t = t.BaseType) {
			FieldInfo f = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (f != null) {
				f.SetValue(target, value);
				return;
			}
		}
		throw new MissingFieldException(target.GetType().Name, field);
	}

	static object GetField(object target, string field)
	{
		for (Type t = target.GetType(); t != null; t = t.BaseType) {
			FieldInfo f = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
			if (f != null)
				return f.GetValue(target);
		}
		throw new MissingFieldException(target.GetType().Name, field);
	}

	static void SetStatic(Type type, string field, object value)
	{
		type.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).SetValue(null, value);
	}

	/// <summary>A fresh, empty game: the object table and the two holders, without starting any threads.</summary>
	static void NewGame()
	{
		SetStatic(typeof(Interaction), "theArray", new Dictionary<String, Projector>());
		SetStatic(typeof(Interaction), "holderArray", new ArrayList { new Holder(), new WeaponsHolder() });
		SetStatic(typeof(Interaction), "deadArray", new List<Projector>());
		SetStatic(typeof(Interaction), "terminatedArray", new List<Projector>());
		Interaction.resetObjectCount();
	}

	/// <summary>
	/// Makes a computer jet. The stand-in sound system doesn't read the files, but the game checks they exist,
	/// so any sound it asks for is created empty and the jet is made again.
	/// </summary>
	/// <summary>
	/// Stands in for the player's own jet, which every offline game has. A real one would start reading the keyboard,
	/// and these checks are about the computer jets.
	/// </summary>
	static void AddPlayer()
	{
		Mission.player = new MissionObjectBase(0, 0, "o", false);
	}

	static Aircraft NewComputerJet(string name)
	{
		Aircraft jet = null;
		WithSounds(() => jet = new Aircraft(0, 1500, name, true, new Track(Options.currentTrack)));
		return jet;
	}

	/// <summary>
	/// Runs the action, and if the game asks for a sound file that isn't there, creates it empty and runs it again.
	/// </summary>
	static void WithSounds(Action action)
	{
		for (int attempt = 0; attempt < 300; attempt++) {
			try {
				action();
				return;
			} catch (Exception e) when (MissingSound(e) != null) {
				string file = MissingSound(e);
				Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
				File.WriteAllBytes(file, new byte[0]);
			}
		}
		throw new InvalidOperationException("Too many sounds missing.");
	}

	static string MissingSound(Exception e)
	{
		if (e is TargetInvocationException && e.InnerException != null)
			e = e.InnerException;
		const string start = "The sound ", end = " could not be found.";
		if (!(e is ArgumentException) || !e.Message.StartsWith(start) || !e.Message.EndsWith(end))
			return null;
		return e.Message.Substring(start.Length, e.Message.Length - start.Length - end.Length);
	}

	/// <summary>
	/// Incoming chat: who a private message is from (for the reply key), and dropping muted players' chat and
	/// private messages, which stays muted after the game restarts (saved by call sign).
	/// </summary>
	static void PrivateMessagesAndMutes()
	{
		Messaging.reset();
		Check("messages: nobody to reply to at first", Messaging.lastSender == null);
		Check("messages: a private message is shown", Messaging.accept(MessageType.privateMessage, "Bob (private): hi there"));
		Check("messages: the reply key answers its sender", Messaging.lastSender == "Bob");
		Check("messages: a server notice isn't taken for a sender", Messaging.accept(MessageType.critical, "Zed isn't on the server any more, so your message wasn't sent.") && Messaging.lastSender == "Bob");
		Messaging.toggleMute("bob");
		Check("messages: muting is by call sign, any case", Messaging.isMuted("Bob"));
		Check("messages: a muted player's private message is dropped", !Messaging.accept(MessageType.privateMessage, "BOB (private): again"));
		Check("messages: a muted player's chat is dropped", !Messaging.accept(MessageType.normal, "Bob: hello room"));
		Check("messages: other players' chat still comes through", Messaging.accept(MessageType.normal, "Ann: hello room"));
		Check("messages: server notices about a muted player still come through", Messaging.accept(MessageType.enterRoom, "Bob has joined the room!"));
		Check("messages: the mute is saved", File.Exists(Path.Combine(TDV.Addendums.File.appPath, "muted.txt"))
			&& File.ReadAllText(Path.Combine(TDV.Addendums.File.appPath, "muted.txt")).Trim() == "bob");
		Messaging.toggleMute("Bob");
		Check("messages: unmuting", !Messaging.isMuted("bob") && Messaging.accept(MessageType.normal, "Bob: back"));
		Check("messages: a call sign with a colon in a chat line", Messaging.senderOfChat("Ace: the: best") == "Ace");
	}

	static int Main()
	{
		soundRoot = Path.Combine(Path.GetTempPath(), "tdv-bot-tests-" + Environment.ProcessId);
		Directory.CreateDirectory(soundRoot);
		Directory.SetCurrentDirectory(soundRoot);
		// Settings the game saves (such as muted players) go here, not into the real game's data folder.
		Environment.SetEnvironmentVariable("TDV_DATA_DIR", Path.Combine(soundRoot, "data"));
		Directory.CreateDirectory(Path.Combine(soundRoot, "data"));
		PlatformServices.Audio = Stand.In<IAudioBackend>();
		PlatformServices.Speech = Stand.In<ISpeechBackend>();
		PlatformServices.Input = Stand.In<IInputBackend>();
		PlatformServices.Desktop = Stand.In<IDesktop>();
		DSound.SoundPath = "s";
		DSound.NSoundPath = "s/n";
		DSound.NumPath = "s/n/ns";
		Options.mode = Options.Modes.deathMatch;
		try {
			SoundsThatWereNeverLoaded();
			LocksDroppedByTheNetwork();
			ComputerJetCrashSound();
			SpectatorSwitchingPlanes();
			ComputerJetStallAndRecovery();
			PracticeRangeTargets(false);
			PracticeRangeTargets(true);
			PrivateMessagesAndMutes();
			StrikeMissions();
		} finally {
			Directory.SetCurrentDirectory(Path.GetTempPath());
			try { Directory.Delete(soundRoot, true); } catch (IOException) { }
		}
		Console.WriteLine(failures == 0 ? "All bot safety checks passed." : failures + " check(s) failed.");
		return failures == 0 ? 0 : 1;
	}

	static void SoundsThatWereNeverLoaded()
	{
		Console.WriteLine("Sounds that were never loaded");
		string error;
		bool playing = true;
		Check("Asking if a missing sound is playing says no", Finishes(() => playing = DSound.isPlaying(null), 1000, out error) && !playing, error);
		Check("Playing a missing sound does nothing", Finishes(() => DSound.PlaySound(null, true, false), 1000, out error), error);
		Check("Playing a missing sound in 3D does nothing", Finishes(() => DSound.PlaySound3d(null, true, false, 1f, 2f, 3f), 1000, out error), error);
	}

	static void LocksDroppedByTheNetwork()
	{
		Console.WriteLine("Locks dropped by the network thread");
		NewGame();
		MissionObjectBase hunter = new MissionObjectBase(0, 0, "hunter", true);
		MissionObjectBase prey = new MissionObjectBase(0, 0, "prey", true);
		hunter.weapon.lockIndex = prey.id;
		Interaction.clearLocks(prey.id);
		Check("The lock stays until the hunter's own thread clears it", hunter.weapon.isValidLock());
		hunter.applyPendingLockClears();
		Check("The hunter's thread then drops the lock", !hunter.weapon.isValidLock());

		// The game used to crash with a null target when a player left between "is the lock valid?" and
		// "where is the target?". Hammer that with the network thread dropping the lock the whole time.
		bool stop = false;
		Thread network = new Thread(() => { while (!Volatile.Read(ref stop)) Interaction.clearLocks(prey.id); });
		network.Start();
		string failure = null;
		try {
			for (int tick = 0; tick < 200000; tick++) {
				hunter.applyPendingLockClears(); // what Holder does before each move
				if (!hunter.weapon.isValidLock())
					hunter.weapon.lockIndex = prey.id;
				if (hunter.weapon.isValidLock()) {
					float distance = Math.Abs(hunter.z - hunter.weapon.getLockedTarget().z);
					if (distance < 0f)
						failure = "impossible distance";
				}
			}
		} catch (Exception e) {
			failure = e.GetType().Name + ": " + e.Message;
		} finally {
			Volatile.Write(ref stop, true);
			network.Join();
		}
		Check("A move never sees its target vanish while another player leaves", failure == null, failure);
	}

	static void ComputerJetCrashSound()
	{
		Console.WriteLine("A computer jet crashing");
		NewGame();
		AddPlayer();
		Stand.SoundsKeepPlaying = true; // like a real crash sound that lasts a few seconds
		try {
			Aircraft bot = NewComputerJet("f1");
			string error;
			bool done = Finishes(() => WithSounds(() => Call(bot, "die", Interaction.Cause.stalled)), 3000, out error);
			Check("A computer jet that stalls into the ground doesn't hold up the game while its crash sound plays", done, error);
		} finally {
			Stand.SoundsKeepPlaying = false;
		}
	}

	static void SpectatorSwitchingPlanes()
	{
		Console.WriteLine("A spectator switching planes");
		NewGame();
		Aircraft watched = NewComputerJet("f1");
		string error;
		watched.setSpectator();
		Check("Starting to follow a plane", Finishes(() => WithSounds(() => Call(watched, "enterSpectatorMode")), 3000, out error), error);
		Check("The followed plane has the cockpit alarms loaded", GetField(watched, "fallAlarm") != null);
		watched.removeSpectator();
		Check("Switching away from a plane that is still flying (L key) doesn't freeze the game",
			Finishes(() => WithSounds(() => Call(watched, "exitSpectatorMode")), 3000, out error), error);
		Check("The plane is still in the game afterwards", !watched.isTerminated);
		Check("Its cockpit alarms were let go", GetField(watched, "fallAlarm") == null);
		Check("Stopping alarms on it afterwards is safe", Finishes(() => Call(watched, "muteAlarms", true), 1000, out error), error);
		Check("A lock warning on it afterwards is safe", Finishes(() => { watched.lockAlert(); watched.stopLockAlert(); }, 1000, out error), error);
	}

	/// <summary>
	/// A practice range target takes off from the runway by itself, climbs to just above the hard deck, cruises
	/// slowly, and never locks on or fires, with classic and with realistic flight.
	/// </summary>
	static void PracticeRangeTargets(bool realisticFlight)
	{
		Console.WriteLine("Practice range targets (" + (realisticFlight ? "realistic" : "classic") + " flight)");
		NewGame();
		AddPlayer();
		bool realistic = Options.realisticFlight;
		Options.realisticFlight = realisticFlight;
		Options.practiceRange = true;
		try {
			Aircraft target = NewComputerJet("f1");
			Check("The game counts this as the practice range", Options.isPracticeRange);
			float lowest = float.MaxValue, highest = 0f, fastest = 0f, slowest = float.MaxValue;
			bool lockedOn = false, everAirborne = false;
			int ticks = 0;
			string error;
			// About ten minutes of flight at the game's tick rate.
			int totalTicks = (int)(600000 / Common.intervalMS);
			bool ok = Finishes(() => {
				for (ticks = 0; ticks < totalTicks; ticks++) {
					WithSounds(target.move);
					if (!target.isOnRunway)
						everAirborne = true;
					if (target.weapon.isValidLock())
						lockedOn = true;
					// Once it has had two minutes to get up there, it should stay up and slow.
					if (ticks * Common.intervalMS > 120000) {
						lowest = Math.Min(lowest, target.z);
						highest = Math.Max(highest, target.z);
						fastest = Math.Max(fastest, target.speed);
						slowest = Math.Min(slowest, target.speed);
					}
				}
			}, 120000, out error);
			Check("Ten minutes of flight run", ok, error + " after " + ticks + " ticks");
			Check("It takes off by itself", everAirborne);
			Check("It stays above the hard deck", lowest > 10000f, "lowest " + lowest);
			Check("It doesn't climb far above it", highest < 10000f + PracticeRange.HeightAboveDeck + 3000f, "highest " + highest);
			Check("It stays slow", fastest < PracticeRange.CruiseSpeed + 150f, "fastest " + fastest);
			Check("But never close to stalling", slowest > 250f, "slowest " + slowest);
			Check("It never locks on to anything", !lockedOn);
			Check("Its jet is still whole", target.damage > 0);
		} finally {
			Options.realisticFlight = realistic;
			Options.practiceRange = false;
		}
	}

	static List<Projector> HolderObjects()
	{
		ArrayList list = (ArrayList)GetField(Interaction.holderAt(0), "projectors");
		List<Projector> r = new List<Projector>();
		foreach (object o in list)
			r.Add((Projector)o);
		return r;
	}

	/// <summary>
	/// Every strike mission that comes with the game: its objects go in and fly for a few minutes without an error,
	/// attackers head for the carrier, patrols move, enemy jets only go after the player, waves arrive on time, and
	/// destroying everything wins.
	/// </summary>
	static void StrikeMissions()
	{
		Console.WriteLine("Strike missions");
		List<StrikeMissionSpec> missions = StrikeMission.builtIn();
		Check("The game's own missions load", missions.Count >= 6, missions.Count + " loaded");
		bool easiestFirst = true;
		for (int i = 1; i < missions.Count; i++)
			easiestFirst &= missions[i - 1].difficulty <= missions[i].difficulty;
		Check("They're listed easiest first", easiestFirst);
		MethodInfo place = typeof(StrikeMission).GetMethod("place", BindingFlags.Static | BindingFlags.NonPublic);
		MethodInfo reset = typeof(StrikeMission).GetMethod("reset", BindingFlags.Static | BindingFlags.NonPublic);
		Options.strikeMission = true;
		try {
			foreach (StrikeMissionSpec m in missions) {
				StrikeMission.current = m;
				// First pass makes any sound files the objects ask for, so the real pass below adds each object once.
				NewGame();
				AddPlayer();
				WithSounds(() => { reset.Invoke(null, null); foreach (StrikeMissionSpec.Placement p in m.placements) place.Invoke(null, new object[] { Interaction.holderAt(0), p }); });
				NewGame();
				AddPlayer();
				Mission.player.x = 2f; Mission.player.y = 2f; Mission.player.z = 12000f;
				reset.Invoke(null, null);
				// The carrier first, as populate does.
				List<StrikeMissionSpec.Placement> order = new List<StrikeMissionSpec.Placement>(m.placements);
				order.Sort((a, b) => (b.kind == StrikeMissionSpec.Kind.carrier).CompareTo(a.kind == StrikeMissionSpec.Kind.carrier));
				int waveEnemies = 0;
				foreach (StrikeMissionSpec.Placement p in order) {
					if (p.isWave) {
						((IList)GetStatic(typeof(StrikeMission), "waves")).Add(Activator.CreateInstance(typeof(StrikeMission).GetNestedType("Wave", BindingFlags.NonPublic)));
						object w = ((IList)GetStatic(typeof(StrikeMission), "waves"))[((IList)GetStatic(typeof(StrikeMission), "waves")).Count - 1];
						SetField(w, "placement", p);
						waveEnemies += p.count;
					} else
						place.Invoke(null, new object[] { Interaction.holderAt(0), p });
				}
				StrikeMission.startClock();
				List<Projector> objs = HolderObjects();
				int expected = 0;
				foreach (StrikeMissionSpec.Placement p in m.placements)
					if (!p.isWave)
						expected += p.count;
				Check(m.name + ": every object is in the game", objs.Count == expected, objs.Count + " of " + expected);
				Check(m.name + ": the game counts it as a strike mission", Options.isStrikeMission && Options.groundAttackRules);
				Dictionary<Projector, float[]> start = new Dictionary<Projector, float[]>();
				foreach (Projector o in objs)
					start[o] = new float[] { o.x, o.y };
				AircraftCarrier carrier = null;
				foreach (Projector o in objs)
					if (o is AircraftCarrier)
						carrier = (AircraftCarrier)o;
				bool lockedOnOthers = false;
				string error;
				// Two minutes of the mission.
				int ticks = (int)(120000 / Common.intervalMS);
				bool ok = Finishes(() => {
					for (int t = 0; t < ticks; t++) {
						foreach (Projector o in HolderObjects()) {
							WithSounds(o.move);
							MissionObjectBase mob = o as MissionObjectBase;
							if (mob != null && mob.weapon != null && mob.weapon.isValidLock()) {
								if (mob.weapon.lockIndex != Mission.player.id)
									lockedOnOthers = true;
							}
						}
						StrikeMission.tick();
					}
				}, 120000, out error);
				Check(m.name + ": two minutes run without an error", ok, error);
				Check(m.name + ": enemies only lock on to the player", !lockedOnOthers);
				if (carrier != null) {
					Check(m.name + ": the carrier stays at anchor", Math.Abs(carrier.x - start[carrier][0]) < 0.01f && Math.Abs(carrier.y - start[carrier][1]) < 0.01f);
					bool closer = true;
					foreach (Projector o in objs)
						if (o is BattleShip)
							closer &= Degrees.getDistanceBetween(o.x, o.y, carrier.x, carrier.y)
								< Degrees.getDistanceBetween(start[o][0], start[o][1], carrier.x, carrier.y) - 1f;
					Check(m.name + ": attackers head for the carrier", closer);
				}
				foreach (Projector o in objs)
					if (o is Tank) {
						Check(m.name + ": tanks drive about", Degrees.getDistanceBetween(o.x, o.y, start[o][0], start[o][1]) > 0.05f
							|| o.direction != 0);
						break;
					}
				// Bring the waves in by moving the clock on.
				if (waveEnemies > 0) {
					// Just after the last wave is due, and before any time limit runs out.
					float last = 0f;
					foreach (StrikeMissionSpec.Placement p in m.placements)
						last = Math.Max(last, p.after);
					SetStatic(typeof(StrikeMission), "startedAtMs", Environment.TickCount64 - (long)((last + 0.1f) * 60000f));
					SetStatic(typeof(StrikeMission), "lastCheckMs", 0L);
					int before = HolderObjects().Count;
					WithSounds(() => StrikeMission.tick());
					Check(m.name + ": waves arrive when due", HolderObjects().Count == before + waveEnemies, (HolderObjects().Count - before) + " of " + waveEnemies);
				}
				// Destroy everything that's left.
				StrikeRules.Outcome result = StrikeRules.Outcome.none;
				foreach (Projector o in HolderObjects()) {
					if (o is AircraftCarrier)
						continue;
					o.damage = 0;
					StrikeMission.onKilled(o);
				}
				result = (StrikeRules.Outcome)GetStatic(typeof(StrikeMission), "outcome");
				Check(m.name + ": destroying every enemy wins", StrikeMission.isOver(false, false) && result == StrikeRules.Outcome.won, result.ToString());
				Check(m.name + ": the status key still answers", StrikeMission.statusText(null).Length > 0);
			}
		} finally {
			Options.strikeMission = false;
			StrikeMission.current = null;
		}
	}

	static object GetStatic(Type type, string field)
	{
		return type.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
	}

	static void ComputerJetStallAndRecovery()
	{
		Console.WriteLine("A computer jet stalling and recovering");
		NewGame();
		AddPlayer();
		bool realistic = Options.realisticFlight;
		Options.realisticFlight = true;
		try {
			Aircraft bot = NewComputerJet("f2");
			bot.isOnRunway = false;
			SetField(bot, "firstMove", false);
			bot.z = 20000f;
			bot.speed = 50f; // far below the stall speed
			string error;
			bool ok = Finishes(() => {
				for (int i = 0; i < 5; i++)
					WithSounds(bot.move);
			}, 5000, out error);
			Check("A slow computer jet flies a few ticks", ok, error);
			Check("It is stalling", (bool)GetField(bot, "isFalling"));
			bot.speed = 600f; // back above the stall speed
			ok = Finishes(() => {
				for (int i = 0; i < 5; i++)
					WithSounds(bot.move);
			}, 5000, out error);
			Check("It recovers from the stall without touching the player's stall alarm", ok, error);
			Check("It is no longer stalling", !(bool)GetField(bot, "isFalling"));
		} finally {
			Options.realisticFlight = realistic;
		}
	}
}

/// <summary>Silent stand-ins for the sound, speech and input systems: every call does nothing and returns a default.</summary>
class Stand : DispatchProxy
{
	public static volatile bool SoundsKeepPlaying;

	public static T In<T>() where T : class
	{
		return Create<T, Stand>();
	}

	protected override object Invoke(MethodInfo method, object[] args)
	{
		Type r = method.ReturnType;
		if (r == typeof(void))
			return null;
		if (r == typeof(ISoundVoice))
			return In<ISoundVoice>();
		if (r == typeof(IStreamVoice))
			return In<IStreamVoice>();
		if (method.Name == "get_BuffersQueued")
			return SoundsKeepPlaying ? 1 : 0;
		if (r == typeof(float) && method.Name == "get_FrequencyRatio")
			return 1f;
		if (r == typeof(string))
			return "";
		if (r.IsValueType)
			return Activator.CreateInstance(r);
		if (r.IsArray)
			return Array.CreateInstance(r.GetElementType(), 0);
		return null;
	}
}
