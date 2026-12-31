//FILE:		ModLog.cs

using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ShuntingCoupler
{
	/// <summary>Player.log + eigene Datei ShuntingCoupler.log (alte Runde: ShuntingCoupler-prev.log).</summary>
	internal static class ModLog
	{
		private const string Prefix = "[ShuntingCoupler] ";
		private static string? path;
		private static bool failed;

		public static void Init()
		{
			if (!Main.Local.ownLogFile || path != null || failed)
				return;
			try
			{
				string dir = Application.persistentDataPath;
				string file = Path.Combine(dir, "ShuntingCoupler.log");
				string prev = Path.Combine(dir, "ShuntingCoupler-prev.log");
				if (File.Exists(file))
				{
					if (File.Exists(prev))
						File.Delete(prev);
					File.Move(file, prev);
				}
				path = file;
			}
			catch (Exception e)
			{
				failed = true;
				Debug.LogWarning(Prefix + "Eigene Logdatei nicht möglich: " + e.Message);
			}
		}

		public static void Info(string msg)
		{
			if (!Main.Local.debugLog)
				return;
			Debug.Log(Prefix + msg);
			Append("I", msg);
		}

		public static void Warning(string msg)
		{
			Debug.LogWarning(Prefix + msg);
			Append("W", msg);
		}

		public static void Error(string msg, Exception? e = null)
		{
			string text = e == null ? msg : msg + ": " + e;
			Main.Mod?.Logger.Error(text);
			Debug.LogError(Prefix + text);
			Append("E", text);
		}

		private static void Append(string level, string msg)
		{
			if (!Main.Local.ownLogFile || failed)
				return;
			if (path == null)
				Init();
			if (path == null)
				return;
			try
			{
				File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + level + " " + msg + Environment.NewLine, new UTF8Encoding(false));
			}
			catch
			{
				failed = true;
			}
		}
	}
}
