using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Deets_NSMB
{
	public enum EnemyPowerup
	{
		FIRE = 0,
		MINI = 1,
		ONE_UP = 2,
		SHELL = 3,
		MEGA = 4,
	}

	internal static class NumberGenerator
	{
		public static uint GetNextRngState(uint v)
		{
			ulong r = (ulong)0x0019660D * v + 0x3C6EF35F;
			return (uint)(r + (r >> 32)) & 0xffffffff;
		}

		public static int GetStandardRandomResult(uint rawPost, uint max)
		{
			return (int)((max * (rawPost & 0x7fff)) >> 15);
		}

		public static int StandardRng(uint state, uint max)
		{
			return (int)((max * (GetNextRngState(state) & 0x7fff)) >> 15);
		}

		private static readonly byte[] redPowerupsNoMega = { 0, 0, 0, 3, 3, 3, 2, 1, 1, 1 };
		private static readonly byte[] redPowerupsMega = { 0, 0, 3, 3, 4, 4, 4, 4, 1, 1 };
		public record class RedBlockItemResult(EnemyPowerup item, bool didExtraRng) { }
		public static RedBlockItemResult RedBlockItem(uint rawPost, bool allowMegas, bool allowMinis)
		{
			// There are two arrays of powerups. One of them contains megas.
			// 0 = fire, 1 = mini, 2 = 1 - up, 3 = shell, 4 = mega
			byte[] powerups = redPowerupsNoMega;
			int maxNonMini = 7;
			if (allowMegas)
			{
				powerups = redPowerupsMega;
				maxNonMini = 8;
			}

			// first rng calculation
			int powerupIndex = GetStandardRandomResult(rawPost, 0x7fff) % 10;
			bool extraStep = false;

			if (!allowMinis && powerups[powerupIndex] == (int)EnemyPowerup.MINI)
			{
				// If index is forbidden, there is another rng calculation.
				// This one is similar to the previous one, except it uses a lower mod value.
				int rand = StandardRng(rawPost, 0x7fff);
				powerupIndex = rand % maxNonMini;
				extraStep = true;
			}

			return new((EnemyPowerup)powerups[powerupIndex], extraStep);
		}

		private static readonly byte[] broPowerupsNoMega = { 0, 0, 0, 1, 1, 1, 3, 3, 3, 2 };
		private static readonly byte[] broPowerupsMega = { 0, 0, 1, 1, 3, 3, 4, 4, 4, 4 };
		public static EnemyPowerup HammerBroItem(uint rawPost, bool allowMegas)
		{
			if (allowMegas)
				return (EnemyPowerup)broPowerupsMega[GetStandardRandomResult(rawPost, 10)];
			else
				return (EnemyPowerup)broPowerupsNoMega[GetStandardRandomResult(rawPost, 10)];
		}


		private const int MAX_CHANGES = 500000;
		public static int CountRngCalls(uint firstValue, uint endValue)
		{
			int count = 0;
			uint v = firstValue;
			while (v != endValue && count < MAX_CHANGES)
			{
				v = GetNextRngState(v);
				count++;
			}

			if (count == MAX_CHANGES)
			{
				MessageBox.Show(
					text: "End state appears to not come after firstState.",
					caption: "NSMB Deets RNG");
			}
			return count;
		}
		public static int CountRngCalls(uint start, uint end, int max)
		{
			int count = 0;
			uint v = start;
			while (v != end && count < max)
			{
				v = GetNextRngState(v);
				count++;
			}

			if (count == max) return -1;
			else return count;
		}
	}
}
