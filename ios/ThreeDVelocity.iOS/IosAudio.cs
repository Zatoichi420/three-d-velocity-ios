/* This source is provided under the GNU AGPLv3 license. You are free to modify and distribute this source and any containing work (such as sound files) provided that:
* - You make available complete source code of modifications, even if the modifications are part of a larger project, and make the modified work available under the same license (GNU AGPLv3).
* - You include all copyright and license notices on the modified source.
* - You state which parts of this source were changed in your work
* Original game copyright (C) Munawar Bijani.
* iOS and iPadOS audio setup added 2026: the game's OpenAL Soft mixer, carried in the app as a framework.
* OpenAL Soft is under the LGPL (https://github.com/kcat/openal-soft).
*/
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using AVFoundation;
using BPCSharedComponent.Platform;
using BPCSharedComponent.Platform.Sdl;

namespace TDV.iOS
{
	/// <summary>
	/// Sets up sound on iPhone and iPad. The game's OpenAL backend (the same one the Mac build uses) opens the
	/// phone's output itself through OpenAL Soft's CoreAudio backend, so only the audio session and the
	/// library lookup are needed here.
	/// </summary>
	public static class IosAudio
	{
		private static bool resolverSet;

		/// <summary>
		/// Makes the app's "openal" library calls go to the OpenAL Soft framework inside the app, since an iOS app
		/// has no libopenal file to find by name.
		/// </summary>
		public static void UseLinkedOpenAl()
		{
			if (resolverSet)
				return;
			resolverSet = true;
			NativeLibrary.SetDllImportResolver(typeof(OpenAlBackend).Assembly, (name, assembly, path) =>
				name == "openal" && NativeLibrary.TryLoad("@rpath/OpenAL.framework/OpenAL", out IntPtr handle) ? handle : IntPtr.Zero);
		}

		/// <summary>
		/// Lets the game play sound with the silent switch on and mixes with nothing else, ready for voice chat
		/// (play and record) when needed.
		/// </summary>
		public static void StartAudioSession(bool withMicrophone)
		{
			AVAudioSession session = AVAudioSession.SharedInstance();
			NSError error;
			session.SetCategory(withMicrophone ? AVAudioSessionCategory.PlayAndRecord : AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.DefaultToSpeaker | AVAudioSessionCategoryOptions.AllowBluetoothA2DP, out error);
			session.SetActive(true, out error);
		}

		/// <summary>
		/// The game's audio service for this phone. Call before anything else uses PlatformServices.Audio.
		/// </summary>
		public static IAudioBackend Create(bool headphone3D)
		{
			UseLinkedOpenAl();
			StartAudioSession(false);
			return new OpenAlBackend(headphone3D);
		}
	}
}
