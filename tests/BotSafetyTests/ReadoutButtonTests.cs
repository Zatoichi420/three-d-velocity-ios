using System;
using TDV;
using A = TDV.Aircraft.Action;

/// <summary>
/// Readouts on game controller buttons: a held readout button switches the other buttons to readouts.
/// </summary>
static class ReadoutButtonTests
{
	public static void run(Action<String, bool, bool> check)
	{
		check("Every readout is a readout action", true, Array.TrueForAll(KeyMap.Readouts, KeyMap.isReadout));
		check("All 17 readouts are listed once", true, KeyMap.Readouts.Length == 17
			&& new System.Collections.Generic.HashSet<A>(KeyMap.Readouts).Count == 17);
		check("The readout button is not a readout", false, KeyMap.isReadout(A.readoutButton));
		check("Fire weapon is not a readout", false, KeyMap.isReadout(A.fireWeapon));

		// With a readout button (button 9, numbered 8)
		check("Readout button held: fire button gives its readout, not a shot", false, KeyMap.buttonActive(A.fireWeapon, 8, true));
		check("Readout button held: speed readout answers", true, KeyMap.buttonActive(A.readSpeed, 8, true));
		check("Readout button up: fire works", true, KeyMap.buttonActive(A.fireWeapon, 8, false));
		check("Readout button up: readouts stay quiet", false, KeyMap.buttonActive(A.readSpeed, 8, false));
		check("The readout button never does anything itself", false, KeyMap.buttonActive(A.readoutButton, 8, true));
		// Without one, readouts are ordinary buttons
		check("No readout button: readouts answer on their own button", true, KeyMap.buttonActive(A.readSpeed, -1, false));
		check("No readout button: other actions as before", true, KeyMap.buttonActive(A.fireWeapon, -1, false));

		// Flight stick defaults: readout button 9, and the readouts sit on buttons that already fire, lock and so on.
		KeyMap.initialize(KeyMap.Device.joystick);
		check("Flight stick default readout button is button 9 (8)", true, KeyMap.readoutButton == 8);
		check("Button 9 was free in the flight stick defaults", true, KeyMap.jsButtonAssignedTo(8, false) == (int)A.readoutButton);
		check("Trigger fires normally", true, KeyMap.jsButtonAssignedTo(0, false) == (int)A.fireWeapon);
		check("Trigger with the readout button held says the speed", true, KeyMap.jsButtonAssignedTo(0, true) == (int)A.readSpeed);
		check("Button 2 with the readout button held says the altitude", true, KeyMap.jsButtonAssignedTo(1, true) == (int)A.readAltitude);
		check("Speed readout is described with the readout button", true, KeyMap.describeJSAssignment(A.readSpeed).StartsWith("hold "));
		check("Readout button meaning is spoken in key help", true, KeyHelp.meaningOf("readoutButton").StartsWith("hold for readouts"));
	}
}
