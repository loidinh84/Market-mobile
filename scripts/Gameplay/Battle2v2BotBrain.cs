using System;
using System.Collections.Generic;
using Godot;
using MarketMobile.Core;

namespace MarketMobile.Gameplay;

/// <summary>
/// Não AI cho đồng đội 2v2 (Offline Bot) và tiếp quản chống AFK 15 giây (PvP 2v2).
/// Luôn tiêu tài nguyên thật từ PlayerSlotState.Economy, không spawn miễn phí.
/// </summary>
public static class Battle2v2BotBrain
{
	public const float AfkTakeoverTimeoutSeconds = 25f;

	public struct BotDecisionContext
	{
		public float MatchElapsed;
		public float OwnBaseHpRatio;
		public int OwnActiveUnits;
		public int TopLaneEnemyCount;
		public int BottomLaneEnemyCount;
		public int TopLaneAllyCount;
		public int BottomLaneAllyCount;
		public bool CanUseBuffItem;
		public bool IsHardDifficulty;
	}

	/// <summary>
	/// Chọn làn triển khai tối ưu: ưu tiên làn đang bị địch ép nặng hơn, mặc định bám làn sở trường (slotIndex % 2).
	/// </summary>
	public static int ChooseBestLane(PlayerSlotState slot, BotDecisionContext ctx)
	{
		int homeLane = slot != null ? (Math.Abs(slot.SlotIndex) % 2) : 0;
		int topPressure = ctx.TopLaneEnemyCount - ctx.TopLaneAllyCount;
		int bottomPressure = ctx.BottomLaneEnemyCount - ctx.BottomLaneAllyCount;

		// Khi Chợ nhà đang nguy hiểm (< 55% HP), ưu tiên tuyệt đối làn bị áp lực lớn hơn
		if (ctx.OwnBaseHpRatio < 0.55f && topPressure != bottomPressure)
		{
			if (topPressure > bottomPressure && ctx.TopLaneEnemyCount > 0) return 0;
			if (bottomPressure > topPressure && ctx.BottomLaneEnemyCount > 0) return 1;
		}

		int homePressure = homeLane == 0 ? topPressure : bottomPressure;
		int otherLane = homeLane == 0 ? 1 : 0;
		int otherPressure = otherLane == 0 ? topPressure : bottomPressure;
		int otherEnemyCount = otherLane == 0 ? ctx.TopLaneEnemyCount : ctx.BottomLaneEnemyCount;

		// Chi viện sang làn đồng đội nếu làn kia đang bị ép rõ rệt hơn làn của mình
		if (otherEnemyCount > 0 && otherPressure > 0 && otherPressure >= homePressure + 2)
		{
			return otherLane;
		}

		// Nếu làn sở trường đang có địch áp sát hoặc bị ép, giữ vững làn sở trường
		if (homePressure > 0)
		{
			return homeLane;
		}

		// Nếu làn kia vẫn đang chịu áp lực dương còn làn mình rảnh, sang bọc lót
		if (otherPressure > 0 && otherEnemyCount > 0)
		{
			return otherLane;
		}

		return homeLane;
	}

	/// <summary>
	/// Chọn nhân vật hợp lệ trong Lineup có thể chi trả bằng kinh tế thật.
	/// Ưu tiên quân chống chịu/cận chiến khi Chợ dưới 50% HP hoặc đang bị ép.
	/// </summary>
	public static int ChooseUnitToDeploy(
		PlayerSlotState slot,
		BotDecisionContext ctx,
		Func<int, bool> canAffordAndReady)
	{
		if (slot == null || canAffordAndReady == null || slot.Lineup == null || slot.Lineup.Count == 0)
		{
			return -1;
		}

		var affordable = new List<int>(slot.Lineup.Count);
		for (int i = 0; i < slot.Lineup.Count; i++)
		{
			int charId = slot.Lineup[i];
			if (charId >= 0 && canAffordAndReady(charId))
			{
				affordable.Add(charId);
			}
		}

		if (affordable.Count == 0) return -1;
		if (affordable.Count == 1) return affordable[0];

		bool underPressure = ctx.OwnBaseHpRatio < 0.50f ||
			(ctx.TopLaneEnemyCount + ctx.BottomLaneEnemyCount) > (ctx.TopLaneAllyCount + ctx.BottomLaneAllyCount + 1);

		var profiles = PlayerDataManager.Instance?.Characters;
		int bestCharId = affordable[0];
		float bestScore = float.MinValue;

		for (int i = 0; i < affordable.Count; i++)
		{
			int charId = affordable[i];
			CharacterProfile profile = profiles != null && charId >= 0 && charId < profiles.Length
				? profiles[charId]
				: null;

			float score = (float)GD.RandRange(0.0, 12.0);
			if (profile != null)
			{
				int totalCost = profile.RedRadishCost + profile.WhiteRadishCost * 2;
				float tankiness = profile.Health * 0.08f + profile.Defense * 1.4f;
				float offense = profile.Damage * 0.9f;

				if (underPressure)
				{
					score += tankiness * 1.35f + offense * 0.45f;
					// Khi khẩn cấp ưu tiên gọi được nhanh, tránh chờ quân quá đắt
					score -= totalCost * 1.5f;
				}
				else
				{
					score += offense * 0.95f + tankiness * 0.45f;
					if (ctx.IsHardDifficulty || ctx.MatchElapsed > 45f)
					{
						score += totalCost * 3.5f;
					}
				}
			}
			else if (underPressure && (charId == 0 || charId == 1 || charId == 4))
			{
				score += 20f;
			}

			if (score > bestScore)
			{
				bestScore = score;
				bestCharId = charId;
			}
		}

		return bestCharId;
	}

	/// <summary>
	/// Cập nhật nhịp suy nghĩ của một slot Bot (OfflineBot hoặc AfkBotTakeover).
	/// </summary>
	public static void TickSlot(
		PlayerSlotState slot,
		float dt,
		BotDecisionContext ctx,
		Func<int, bool> canAffordAndReady,
		Func<PlayerSlotState, int, int, bool> tryDeployUnit,
		Func<PlayerSlotState, bool> tryUpgradeOrSupport)
	{
		if (slot == null || !slot.IsBotControlled || dt <= 0f) return;

		slot.BotThinkTimer -= dt;
		if (slot.BotThinkTimer > 0f) return;

		float minInterval = ctx.IsHardDifficulty ? 1.15f : 1.85f;
		float maxInterval = ctx.IsHardDifficulty ? 1.95f : 2.95f;
		slot.BotThinkTimer = (float)GD.RandRange(minInterval, maxInterval);

		// 1. Thử nâng cấp Nhà Chợ / dùng vật phẩm chi viện khi dư vàng hoặc có thể buff
		if (tryUpgradeOrSupport != null && (ctx.CanUseBuffItem || (slot.Economy != null && slot.Economy.MatchGold >= 35)))
		{
			tryUpgradeOrSupport(slot);
		}

		// 2. Triển khai quân theo giới hạn pop cap riêng và kinh tế thật của slot
		if (ctx.OwnActiveUnits >= slot.MaxUnits) return;
		if (tryDeployUnit == null) return;

		int chosenLane = ChooseBestLane(slot, ctx);
		int charId = ChooseUnitToDeploy(slot, ctx, canAffordAndReady);
		if (charId < 0) return;

		slot.SelectedLane = chosenLane;
		tryDeployUnit(slot, charId, chosenLane);
	}
}
