using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Reflection;
using System.Runtime.Loader;
using Android.App;
using Android.Content;
using Android.Util;

namespace CelesteAndroid
{
	public static class CelesteLauncher
	{
		public static void Run(Context context)
		{
			string gameDir = GameInstaller.GameDir(context);
			AppLog.Info(GameActivity.LogTag, $"Iniciando Celeste de {gameDir}");
			AppLog.Info(GameActivity.LogTag, "Runtime: " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription
				+ " | mono=" + (Type.GetType("Mono.Runtime", false) != null)
				+ " | " + System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier);

			AppContext.SetData("CelesteAndroid.Platform", "Android");
			AppContext.SetData("CelesteAndroid.PrefPath", GameInstaller.UserDir(context));
			AppContext.SetData("CelesteAndroid.BackgroundPath", GameInstaller.BackgroundPng(context));
			AppContext.SetData("CelesteAndroid.TouchLayoutPath", GameInstaller.TouchLayoutFile(context));

			AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", gameDir + Path.DirectorySeparatorChar);
			Environment.CurrentDirectory = gameDir;

			AppContext.SetData("CelesteAndroid.GameDir", gameDir);
			AppContext.SetData("CelesteAndroid.ModsDir", EverestInstaller.ModsDir(context));

			string dll = GameInstaller.PatchedDll(context);
			bool everest = AppContext.GetData("CelesteAndroid.UseEverest") as string == "1" && EverestInstaller.IsSupported && EverestInstaller.IsInstalled(context);
			if (everest)
			{
				dll = EverestInstaller.PatchedDll(context);
				string everestDir = EverestInstaller.EverestDir(context);
				AppLog.Info(GameActivity.LogTag, "Everest ativado: " + dll);
				Directory.CreateDirectory(EverestInstaller.ModsDir(context));
				string launchFile = Path.Combine(gameDir, "everest-launch.txt");
				if (!File.Exists(launchFile))
					File.WriteAllText(launchFile, "--disable-splash\n");
				InstallDiagnostics(gameDir);
				if (context is Activity activity)
					AppContext.SetData("CelesteAndroid.Restart", (Action)(() => RestartGame(activity)));
				PatchMonoModCoreForAndroid(everestDir);
				PrepareEverestFiles(context, gameDir, everestDir, dll);
				ForceLinuxPlatform();
				AssemblyLoadContext.Default.Resolving += (ctx, name) =>
				{
					try
					{
						if (name.Name == "Celeste")
							return ctx.LoadFromAssemblyPath(dll);
						string candidate = Path.Combine(everestDir, name.Name + ".dll");
						if (File.Exists(candidate))
							return ctx.LoadFromAssemblyPath(candidate);
						return FindLoadedAssembly(name.Name);
					}
					catch (Exception e)
					{
						AppLog.Warn(GameActivity.LogTag, $"Falha ao resolver {name.Name}: {e.Message}");
						return null;
					}
				};
			}

			Assembly celeste = AssemblyLoadContext.Default.LoadFromAssemblyPath(dll);
			if (everest)
			{
				SetEntryAssembly(celeste);
				var reportedNames = new System.Collections.Generic.HashSet<string>();
				AppDomain.CurrentDomain.AssemblyResolve += (_, resolveArgs) =>
				{
					string requested = new AssemblyName(resolveArgs.Name).Name ?? "";
					Assembly? loaded = FindLoadedAssembly(requested);
					if (loaded != null && reportedNames.Add(requested))
						AppLog.Info(GameActivity.LogTag, "AssemblyResolve: " + requested);
					return loaded;
				};
			}

			const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

			Type engine = celeste.GetType("Monocle.Engine", throwOnError: true)!;
			FieldInfo? assemblyDirField = engine.GetField("AssemblyDirectory", Any);
			if (assemblyDirField != null)
			{
				assemblyDirField.SetValue(null, gameDir);
			}
			else
			{
				PropertyInfo? assemblyDirProp = engine.GetProperty("AssemblyDirectory", Any);
				if (assemblyDirProp?.CanWrite == true)
					assemblyDirProp.SetValue(null, gameDir);
				else
					AppLog.Warn(GameActivity.LogTag, "Monocle.Engine.AssemblyDirectory não encontrado; seguindo sem definir.");
			}

			Type celesteType = celeste.GetType("Celeste.Celeste", throwOnError: true)!;
			MethodInfo main = celesteType.GetMethod("Main", Any)
				?? throw new MissingMethodException("Celeste.Celeste.Main não encontrado. Métodos estáticos: "
					+ string.Join(", ", celesteType.GetMethods(Any).Select(m => m.Name).Distinct().Take(30)));

			AppLog.Info(GameActivity.LogTag, $"Chamando {main.DeclaringType}.{main.Name} ({main.GetParameters().Length} parâmetro(s))");
			object?[]? args = main.GetParameters().Length == 0 ? null : new object?[] { Array.Empty<string>() };
			try
			{
				main.Invoke(null, args);
				AppLog.Warn(GameActivity.LogTag, "Celeste.Main retornou (o jogo encerrou sozinho).");
			}
			catch (TargetInvocationException e) when (e.InnerException != null)
			{
				AppLog.Error(GameActivity.LogTag, "Celeste.Main lançou exceção: " + e.InnerException);
				throw;
			}
			finally
			{
				if (everest)
					DumpEverestLogs(gameDir);
			}
		}

		private static Assembly? FindLoadedAssembly(string? simpleName)
		{
			if (string.IsNullOrEmpty(simpleName))
				return null;
			foreach (AssemblyLoadContext alc in AssemblyLoadContext.All)
			{
				foreach (Assembly asm in alc.Assemblies)
				{
					if (string.Equals(asm.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
						return asm;
				}
			}
			return null;
		}

		private static void SetEntryAssembly(Assembly assembly)
		{
			try
			{
				foreach (FieldInfo field in typeof(Assembly).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
				{
					if (field.Name.Contains("entry", StringComparison.OrdinalIgnoreCase) && field.FieldType.IsAssignableFrom(assembly.GetType()))
					{
						field.SetValue(null, assembly);
						AppLog.Info(GameActivity.LogTag, "Entry assembly definido em " + field.Name + " -> " + Assembly.GetEntryAssembly()?.GetName().Name);
						return;
					}
				}
				string fields = string.Join(", ", typeof(Assembly).GetFields(BindingFlags.Static | BindingFlags.NonPublic).Select(f => f.Name));
				AppLog.Warn(GameActivity.LogTag, "Campo do entry assembly não encontrado. Campos estáticos: " + fields);
			}
			catch (Exception e)
			{
				AppLog.Warn(GameActivity.LogTag, "Falha ao definir o entry assembly: " + e.Message);
			}
		}

		private static void CopyIfDifferent(string source, string dest)
		{
			if (!File.Exists(source))
				return;
			if (File.Exists(dest)
				&& new FileInfo(dest).Length == new FileInfo(source).Length
				&& File.GetLastWriteTimeUtc(dest) >= File.GetLastWriteTimeUtc(source))
				return;
			File.Copy(source, dest, overwrite: true);
		}

		private static void CopyAsset(Context context, string asset, string dest)
		{
			if (File.Exists(dest))
				return;
			using Stream input = context.Assets!.Open(asset);
			using FileStream output = File.Create(dest);
			input.CopyTo(output);
		}

		private static void PrepareEverestFiles(Context context, string gameDir, string everestDir, string dll)
		{
			try
			{
				string rules = Path.Combine(everestDir, "Celeste.Mod.mm.dll");
				foreach (string target in new[] { Path.GetDirectoryName(dll)!, gameDir })
					CopyIfDifferent(rules, Path.Combine(target, "Celeste.Mod.mm.dll"));

				foreach (string file in Directory.GetFiles(everestDir, "*.dll"))
				{
					CopyIfDifferent(file, Path.Combine(gameDir, Path.GetFileName(file)));
					CopyIfDifferent(file, Path.Combine(gameDir, Path.GetFileNameWithoutExtension(file)));
				}

				foreach (string name in context.Assets!.List("patcher/refs") ?? Array.Empty<string>())
				{
					CopyAsset(context, "patcher/refs/" + name, Path.Combine(gameDir, name));
					CopyAsset(context, "patcher/refs/" + name, Path.Combine(gameDir, Path.GetFileNameWithoutExtension(name)));
				}
				foreach (string name in new[] { "FNA", "Steamworks.NET", "MonoMod.Patcher" })
				{
					CopyAsset(context, "patcher/" + name + ".dll", Path.Combine(gameDir, name + ".dll"));
					CopyAsset(context, "patcher/" + name + ".dll", Path.Combine(gameDir, name));
				}
			}
			catch (Exception e)
			{
				AppLog.Warn(GameActivity.LogTag, "Falha ao preparar os arquivos do Everest: " + e);
			}
		}

		private static void RestartGame(Activity activity)
		{
			AppLog.Info(GameActivity.LogTag, "Everest pediu reinício; reiniciando o jogo.");
			var game = new Intent(activity, typeof(GameActivity));
			if (activity.Intent?.Extras != null)
				game.PutExtras(activity.Intent.Extras);
			game.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTask);

			var restart = new Intent(activity, typeof(RestartActivity));
			restart.PutExtra(RestartActivity.ExtraGame, game);
			restart.PutExtra(RestartActivity.ExtraPid, Android.OS.Process.MyPid());
			restart.AddFlags(ActivityFlags.NewTask);
			activity.StartActivity(restart);
			Task.Delay(300).ContinueWith(_ => Android.OS.Process.KillProcess(Android.OS.Process.MyPid()));
		}

		private static void PatchMonoModCoreForAndroid(string everestDir)
		{
			try
			{
				string path = Path.Combine(everestDir, "MonoMod.Core.dll");
				if (!File.Exists(path))
				{
					AppLog.Warn(GameActivity.LogTag, "MonoMod.Core.dll não encontrado em " + everestDir);
					return;
				}

				CelesteAndroid.Patcher.MonoModCoreFix.Apply(path, m => AppLog.Info(GameActivity.LogTag, m));

				Assembly? loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "MonoMod.Core");
				if (loaded != null)
					AppLog.Warn(GameActivity.LogTag, "MonoMod.Core já estava carregado (" + loaded.Location + "); a cópia corrigida pode não ser usada.");
				else
					loaded = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);

				AppLog.Info(GameActivity.LogTag, "Tamanho de página: " + Environment.SystemPageSize);
				TestExceptionHelper(loaded);
			}
			catch (Exception e)
			{
				AppLog.Error(GameActivity.LogTag, "Falha ao ajustar MonoMod.Core: " + e);
			}
		}

		private static void TestExceptionHelper(Assembly core)
		{
			string? temp = null;
			try
			{
				string arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture switch
				{
					System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
					System.Runtime.InteropServices.Architecture.Arm => "arm",
					System.Runtime.InteropServices.Architecture.X64 => "x86_64",
					_ => "x86",
				};
				string? resource = core.GetManifestResourceNames().FirstOrDefault(n => n.Contains("exhelper_linux_" + arch) && !(arch == "arm" && n.Contains("exhelper_linux_arm64")));
				if (resource == null)
				{
					AppLog.Warn(GameActivity.LogTag, "exhelper: recurso não encontrado. Recursos: " + string.Join(", ", core.GetManifestResourceNames()));
					return;
				}

				temp = Path.Combine(Path.GetTempPath(), "exhelper-test.so");
				using (Stream s = core.GetManifestResourceStream(resource)!)
				using (FileStream f = File.Create(temp))
					s.CopyTo(f);

				IntPtr handle = System.Runtime.InteropServices.NativeLibrary.Load(temp);
				foreach (string export in new[] { "mmh_clear_cache", "eh_native_to_managed" })
					AppLog.Info(GameActivity.LogTag, $"exhelper: {export} = {(System.Runtime.InteropServices.NativeLibrary.TryGetExport(handle, export, out _) ? "ok" : "AUSENTE")}");
				System.Runtime.InteropServices.NativeLibrary.Free(handle);
				AppLog.Info(GameActivity.LogTag, "exhelper: biblioteca nativa carregada com sucesso.");
			}
			catch (Exception e)
			{
				AppLog.Error(GameActivity.LogTag, "exhelper: falha ao carregar a biblioteca nativa: " + e.Message);
			}
			finally
			{
				try { if (temp != null) File.Delete(temp); } catch { }
			}
		}

		private static void ForceLinuxPlatform()
		{
			try
			{
				Assembly utils = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "MonoMod.Utils")
					?? Assembly.Load(new AssemblyName("MonoMod.Utils"));
				Type detection = utils.GetType("MonoMod.Utils.PlatformDetection", throwOnError: true)!;

				object? detected = detection.GetProperty("OS", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
				FieldInfo? os = detection.GetField("os", BindingFlags.NonPublic | BindingFlags.Static);
				AppLog.Info(GameActivity.LogTag, $"MonoMod detectou o SO como: {detected}");
				if (os == null)
				{
					AppLog.Warn(GameActivity.LogTag, "PlatformDetection.os não encontrado; membros: "
						+ string.Join(", ", detection.GetFields(BindingFlags.NonPublic | BindingFlags.Static).Select(f => f.Name)));
					return;
				}
				if (os.GetValue(null)?.ToString() == "Android")
				{
					os.SetValue(null, Enum.Parse(os.FieldType, "Linux"));
					AppLog.Info(GameActivity.LogTag, "MonoMod: SO trocado de Android para Linux.");
				}
			}
			catch (Exception e)
			{
				AppLog.Error(GameActivity.LogTag, "Falha ao ajustar a detecção de plataforma do MonoMod: " + e);
			}
		}

		private static void InstallDiagnostics(string gameDir)
		{

			Console.SetOut(new LogcatWriter("[out] "));
			Console.SetError(new LogcatWriter("[err] "));

			AppDomain.CurrentDomain.UnhandledException += (_, e) =>
				AppLog.Error(GameActivity.LogTag, "UnhandledException: " + e.ExceptionObject);
			TaskScheduler.UnobservedTaskException += (_, e) =>
				AppLog.Error(GameActivity.LogTag, "UnobservedTaskException: " + e.Exception);
			AppDomain.CurrentDomain.ProcessExit += (_, _) =>
				AppLog.Warn(GameActivity.LogTag, "ProcessExit chamado. Pilha: " + Environment.StackTrace);
		}

		private static void DumpEverestLogs(string gameDir)
		{
			string[] candidates =
			{
				Path.Combine(gameDir, "log.txt"),
				Path.Combine(gameDir, "Everest", "log.txt"),
				Path.Combine(gameDir, "error_log.txt"),
				Path.Combine(gameDir, "Logs", "log.txt"),
			};
			foreach (string file in candidates)
			{
				try
				{
					if (!File.Exists(file))
						continue;
					string[] lines = File.ReadAllLines(file);
					AppLog.Info(GameActivity.LogTag, $"--- {file} (últimas {Math.Min(60, lines.Length)} linhas) ---");
					foreach (string line in lines.Skip(Math.Max(0, lines.Length - 60)))
						AppLog.Info(GameActivity.LogTag, line);
				}
				catch (Exception e)
				{
					AppLog.Warn(GameActivity.LogTag, $"Não consegui ler {file}: {e.Message}");
				}
			}
		}

		private sealed class LogcatWriter(string prefix) : TextWriter
		{
			private readonly StringBuilder line = new();

			public override Encoding Encoding => Encoding.UTF8;

			public override void Write(char value)
			{
				lock (line)
				{
					if (value == '\n')
					{
						AppLog.Info(GameActivity.LogTag, prefix + line);
						line.Clear();
					}
					else if (value != '\r')
					{
						line.Append(value);
					}
				}
			}

			public override void Write(string? value)
			{
				if (value == null)
					return;
				foreach (char c in value)
					Write(c);
			}

			public override void Flush()
			{
				lock (line)
				{
					if (line.Length > 0)
					{
						AppLog.Info(GameActivity.LogTag, prefix + line);
						line.Clear();
					}
				}
			}
		}
	}
}
