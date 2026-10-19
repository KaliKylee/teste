using System;
using System.IO;
using System.Linq;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace CelesteAndroid.Patcher
{

	public static class MonoModCoreFix
	{

		private sealed class NoResolver : IAssemblyResolver
		{
			public AssemblyDefinition Resolve(AssemblyNameReference name) => throw new AssemblyResolutionException(name);
			public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) => throw new AssemblyResolutionException(name);
			public void Dispose() { }
		}

		private const int GlibcPageSize = 30;
		private const int BionicPageSize = 39;
		private const string TempTemplate = "/tmp/mm-exhelper.so.XXXXXX";
		private const string RelativeTemplate = ".////mm-exhelper.so.XXXXXX";

		public static void Apply(string dllPath, Action<string> log)
		{
			byte[] data = File.ReadAllBytes(dllPath);
			bool changed = false;

			using (var input = new MemoryStream(data))
			{
				ModuleDefinition module = ModuleDefinition.ReadModule(input, new ReaderParameters(ReadingMode.Deferred) { AssemblyResolver = new NoResolver() });
				int errno = 0, sysconf = 0;

				foreach (TypeDefinition type in module.GetTypes())
				{
					foreach (MethodDefinition method in type.Methods)
					{
						if (method.HasPInvokeInfo && method.PInvokeInfo.EntryPoint == "__errno_location")
						{
							method.PInvokeInfo.EntryPoint = "__errno";
							errno++;
						}

						if (!method.HasBody)
							continue;

						foreach (Instruction call in method.Body.Instructions)
						{
							if (call.OpCode != OpCodes.Call || call.Operand is not MethodReference target)
								continue;
							if (target.Name != "Sysconf" || target.DeclaringType.Name != "Unix")
								continue;

							Instruction? arg = call.Previous;
							if (arg == null)
								continue;
							if (arg.OpCode == OpCodes.Ldc_I4_S && arg.Operand is sbyte b && b == GlibcPageSize)
							{
								arg.Operand = (sbyte)BionicPageSize;
								sysconf++;
							}
							else if (arg.OpCode == OpCodes.Ldc_I4 && arg.Operand is int i && i == GlibcPageSize)
							{
								arg.Operand = BionicPageSize;
								sysconf++;
							}
						}
					}
				}

				if (errno > 0 || sysconf > 0)
				{
					using var output = new MemoryStream();
					module.Write(output);
					data = output.ToArray();
					changed = true;
					log($"MonoMod.Core: __errno_location -> __errno ({errno}x), sysconf(PageSize) 30 -> {BionicPageSize} ({sysconf}x).");
				}
			}

			byte[] from = Encoding.ASCII.GetBytes(TempTemplate);
			byte[] to = Encoding.ASCII.GetBytes(RelativeTemplate);
			int templates = 0;
			for (int i = 0; i <= data.Length - from.Length; i++)
			{
				int j = 0;
				while (j < from.Length && data[i + j] == from[j]) j++;
				if (j != from.Length) continue;
				Array.Copy(to, 0, data, i, to.Length);
				templates++;
				i += from.Length - 1;
			}
			if (templates > 0)
			{
				changed = true;
				log($"MonoMod.Core: /tmp -> diretório atual ({templates}x).");
			}

			if (changed)
				File.WriteAllBytes(dllPath, data);
			else
				log("MonoMod.Core: nada a ajustar (já corrigido).");
		}
	}
}
