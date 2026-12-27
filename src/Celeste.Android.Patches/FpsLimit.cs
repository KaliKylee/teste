using System;
using Monocle;

namespace CelesteAndroid
{
	public static class FpsLimit
	{
		public static int Normalize(int fps)
		{
			int[] allowed = HostConfig.FpsLimits;
			if (allowed.Length == 0)
				return 60;
			int best = allowed[0];
			int bestDelta = Math.Abs(best - fps);
			foreach (int value in allowed)
			{
				if (value == fps)
					return fps;
				int delta = Math.Abs(value - fps);
				if (delta < bestDelta)
				{
					best = value;
					bestDelta = delta;
				}
			}
			return best;
		}

		public static void Apply(int fps)
		{
			fps = Normalize(fps);
			Engine? engine = Engine.Instance;
			if (engine == null)
				return;
			engine.IsFixedTimeStep = true;
			engine.TargetElapsedTime = TimeSpan.FromSeconds(1.0 / fps);
			engine.ResetElapsedTime();
		}
	}
}
