using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Util;

namespace CelesteAndroid
{
	public static class AppLog
	{
		private const long MaxFileBytes = 3L << 20;
		private static readonly object gate = new();
		private static readonly string[] Names = { "launcher", "game" };
		private static StreamWriter? writer;
		private static string? currentPath;
		private static bool started;

		public static string LogsDir(Context context) => Path.Combine(context.FilesDir!.AbsolutePath, "logs");

		public static void Init(Context context, string name)
		{
			lock (gate)
			{
				if (started)
					return;
				started = true;
				try
				{
					Directory.CreateDirectory(LogsDir(context));
					currentPath = Path.Combine(LogsDir(context), name + ".log");
					Open();
					Write($"===== sessão {DateTime.Now:yyyy-MM-dd HH:mm:ss} [{name}] pid={Android.OS.Process.MyPid()} =====");
					Write(DeviceInfo(context));
					HookExceptions();
					StartLogcat();
					if (OperatingSystem.IsAndroidVersionAtLeast(30))
						LogExitReasons(context);
				}
				catch (Exception e)
				{
					Log.Warn(GameActivity.LogTag, "AppLog.Init falhou: " + e);
				}
			}
		}

		public static void Info(string tag, string message)
		{
			Log.Info(tag, message);
			Write($"{DateTime.Now:HH:mm:ss.fff} I/{tag}: {message}");
		}

		public static void Warn(string tag, string message)
		{
			Log.Warn(tag, message);
			Write($"{DateTime.Now:HH:mm:ss.fff} W/{tag}: {message}");
		}

		public static void Error(string tag, string message)
		{
			Log.Error(tag, message);
			Write($"{DateTime.Now:HH:mm:ss.fff} E/{tag}: {message}");
		}

		private static readonly System.Text.RegularExpressions.Regex AnsiCodes = new("\u001b\\[[0-9;]*m");

		public static void Write(string line)
		{
			line = AnsiCodes.Replace(line, "");
			lock (gate)
			{
				try
				{
					if (writer == null)
						return;
					if (writer.BaseStream.Length > MaxFileBytes)
					{
						writer.Dispose();
						File.Move(currentPath!, currentPath + ".old", overwrite: true);
						Open();
					}
					writer.WriteLine(line);
				}
				catch (Exception)
				{
				}
			}
		}

		public static string ReadAll(Context context, int maxChars = 120_000)
		{
			var sb = new StringBuilder();
			foreach (string name in Names)
				AppendFile(sb, name + ".log", Path.Combine(LogsDir(context), name + ".log"), lastSessionOnly: true);
			AppendFile(sb, "everest-install.log", EverestInstaller.LogFile(context), lastSessionOnly: false);
			string text = sb.ToString();
			return text.Length > maxChars ? text[^maxChars..] : text;
		}

		public static void Clear(Context context)
		{
			lock (gate)
			{
				if (!Directory.Exists(LogsDir(context)))
					return;
				foreach (string file in Directory.GetFiles(LogsDir(context)))
				{
					try
					{
						using var fs = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
						fs.SetLength(0);
					}
					catch (Exception)
					{
					}
				}
				try
				{
					string everest = EverestInstaller.LogFile(context);
					if (File.Exists(everest))
						File.Delete(everest);
				}
				catch (Exception)
				{
				}
			}
		}

		private static void Open()
		{
			writer = new StreamWriter(new FileStream(currentPath!, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false))
			{
				AutoFlush = true,
			};
		}

		private static void AppendFile(StringBuilder sb, string title, string path, bool lastSessionOnly)
		{
			if (!File.Exists(path))
				return;
			try
			{
				using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
				const int Tail = 400_000;
				if (fs.Length > Tail)
					fs.Seek(-Tail, SeekOrigin.End);
				using var reader = new StreamReader(fs, Encoding.UTF8);
				string content = reader.ReadToEnd();
				if (lastSessionOnly)
				{
					int start = content.LastIndexOf("===== sessão", StringComparison.Ordinal);
					if (start > 0)
						content = content[start..];
				}
				if (content.Length == 0)
					return;
				sb.Append("######## ").Append(title).Append(" ########\n").Append(content);
				if (!content.EndsWith('\n'))
					sb.Append('\n');
				sb.Append('\n');
			}
			catch (Exception e)
			{
				sb.Append("######## ").Append(title).Append(" (erro ao ler: ").Append(e.Message).Append(") ########\n");
			}
		}

		private static string DeviceInfo(Context context)
		{
			var sb = new StringBuilder();
			try
			{
				string version = context.PackageManager!.GetPackageInfo(context.PackageName!, 0)!.VersionName ?? "?";
				sb.Append($"app={version} ");
			}
			catch (Exception)
			{
			}
			sb.Append($"aparelho={Build.Manufacturer} {Build.Model} android={Build.VERSION.Release} sdk={(int)Build.VERSION.SdkInt} ");
			sb.Append($"abis={string.Join(",", Build.SupportedAbis ?? Array.Empty<string>())} ");
			sb.Append($"processo={System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} ");
			try
			{
				var am = (ActivityManager)context.GetSystemService(Context.ActivityService)!;
				var info = new ActivityManager.MemoryInfo();
				am.GetMemoryInfo(info);
				sb.Append($"ram_livre={info.AvailMem >> 20}MB ram_total={info.TotalMem >> 20}MB baixa_memoria={info.LowMemory}");
			}
			catch (Exception)
			{
			}
			return sb.ToString();
		}

		private static void HookExceptions()
		{
			AppDomain.CurrentDomain.UnhandledException += (_, e) =>
				Write("[FATAL] UnhandledException: " + e.ExceptionObject);
			TaskScheduler.UnobservedTaskException += (_, e) =>
				Write("[ERRO] Task não observada: " + e.Exception);
			Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) =>
				Write("[FATAL] Exceção não tratada: " + e.Exception);
		}

		private static void StartLogcat()
		{
			string myPid = Android.OS.Process.MyPid().ToString();
			var thread = new Thread(() =>
			{
				try
				{
					Java.Lang.Process process = Java.Lang.Runtime.GetRuntime()!.Exec(new[] { "logcat", "-v", "threadtime" })!;
					var errThread = new Thread(() =>
					{
						try
						{
							using var err = new StreamReader(process.ErrorStream!);
							string? errLine;
							while ((errLine = err.ReadLine()) != null)
								Write("[logcat stderr] " + errLine);
						}
						catch (Exception)
						{
						}
					})
					{
						IsBackground = true,
						Name = "AppLog.logcat.err",
					};
					errThread.Start();

					Write("[AppLog] captura do logcat iniciada");
					using var reader = new StreamReader(process.InputStream!);
					string? line;
					while ((line = reader.ReadLine()) != null)
					{
						if (line.Contains(GameActivity.LogTag + ": "))
							continue;
						string[] parts = line.Split(' ', 5, StringSplitOptions.RemoveEmptyEntries);
						bool mine = parts.Length > 3 && parts[2] == myPid;
						bool system = line.Contains(" DEBUG ") || line.Contains("AndroidRuntime") || line.Contains("libc ") || line.Contains("tombstoned");
						if (mine || system)
							Write(line);
					}
					Write("[AppLog] captura do logcat terminou, código=" + process.WaitFor());
				}
				catch (Exception e)
				{
					Write("[AppLog] logcat indisponível: " + e);
				}
			})
			{
				IsBackground = true,
				Name = "AppLog.logcat",
			};
			thread.Start();
		}

		[System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
		private static void LogExitReasons(Context context)
		{
			try
			{
				var am = (ActivityManager)context.GetSystemService(Context.ActivityService)!;
				IList<ApplicationExitInfo>? list = am.GetHistoricalProcessExitReasons(context.PackageName, 0, 6);
				if (list == null)
					return;
				foreach (ApplicationExitInfo r in list)
				{
					string timeText = DateTimeOffset.FromUnixTimeMilliseconds(r.Timestamp).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
					Write($"[saída anterior] {timeText} proc={r.ProcessName} pid={r.Pid} motivo={r.Reason} status={r.Status} desc={r.Description}");
				}
			}
			catch (Exception e)
			{
				Write("[AppLog] não foi possível ler os motivos de saída: " + e.Message);
			}
		}
	}
}
