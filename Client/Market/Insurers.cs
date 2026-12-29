using System.Globalization;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.Insurance;
using HarmonyLib;
using TMPro;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>
/// trader_insurance is done by the server half. The game's part is to open its insurance window for it, and to count the right money
/// there.
/// </summary>
[HarmonyPatch(typeof(PerkManager), nameof(PerkManager.BuildAggregateState))]
internal static class InsuranceOpenPatch
{
    // What asks for PerkManager.DisableInsurance reads this value directly, so it has to be right itself.
    private static void Postfix(PerkManager __instance)
    {
        if (__instance._runtimeState?.GetBoolValue(EPerkRuntimeStatId.DisableInsurance) is not { Value: true } disabled) return;
        if (CustomEffects.Of(__instance, MoreEffects.Insurance).Any()) disabled.Value = false;
    }
}

/// <summary>The insurance window only knows roubles. The numbers from the server are already in the trader's own money.</summary>
internal static class InsuranceMoney
{
    /// <summary>Whether the character has the effect.</summary>
    public static bool Any(InsuranceCompany? insurance) => CustomEffects.Of(insurance?._profile, MoreEffects.Insurance).Any();

    /// <summary>The money that the trader picked in the window takes.</summary>
    public static MongoID Of(InsuranceCompany? insurance)
    {
        var trader = insurance?.SelectedInsurerId;
        var effect = CustomEffects.Of(insurance?._profile, MoreEffects.Insurance).FirstOrDefault(e => (string?)e["traderId"] == trader);
        return effect is null ? CurrencyUtil.ROUBLE_ID : new MongoID((string)effect["currency"]!);
    }

    /// <summary>The sign is a picture beside the number, which the game itself never changes.</summary>
    public static void SetSign(TextMeshProUGUI? label, MongoID money)
    {
        if (label == null || label.transform.parent is not { } group) return;
        foreach (var picture in group.GetComponentsInChildren<Image>(true))
        {
            if (!picture.name.Contains("Icon", StringComparison.OrdinalIgnoreCase)) continue;
            picture.sprite = EFTHardSettings.Instance.StaticIcons.GetSmallCurrencySign(new Il2CppSystem.Nullable<MongoID>(money), false);
        }
    }
}

[HarmonyPatch(typeof(InsurerParametersPanel), nameof(InsurerParametersPanel.UpdateLabels))]
internal static class InsurerLabelsPatch
{
    /// <summary>While the Postfix has the panel write its labels once more.</summary>
    private static bool _rewriting;

    // Counted anew every time, since the roubles below may not be roubles.
    private static void Prefix(InsurerParametersPanel __instance, ref bool updateMoneySums)
    {
        if (!_rewriting && InsuranceMoney.Any(__instance._insurance)) updateMoneySums = true;
    }

    private static void Postfix(InsurerParametersPanel __instance, int moneyToPay, bool updateMoneyToPay)
    {
        if (_rewriting || !InsuranceMoney.Any(__instance._insurance)) return;
        var money = InsuranceMoney.Of(__instance._insurance);
        InsuranceMoney.SetSign(__instance._cashInStash, money);
        InsuranceMoney.SetSign(__instance._sumToPay, money);
        if (money == CurrencyUtil.ROUBLE_ID || __instance._moneySums is not { } sums) return;

        // The panel only looks at the roubles, so they get the sum of the trader's money.
        var currency = CurrencyUtil.GetCurrencyTypeById(money);
        sums[ECurrencyType.RUB] = sums.ContainsKey(currency) ? sums[currency] : 0;
        _rewriting = true;
        try
        {
            __instance.UpdateLabels(moneyToPay, updateMoneyToPay, false);
        }
        finally
        {
            _rewriting = false;
        }
        // It writes this one only when it counts, which would be the roubles again.
        if (__instance._cashInStash is { } cash)
            cash.text = ((int)sums[ECurrencyType.RUB]).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');
    }
}

[HarmonyPatch(typeof(ItemToInsurePanel), nameof(ItemToInsurePanel.UpdatePrice), typeof(int), typeof(int))]
internal static class InsuredItemPricePatch
{
    private static void Postfix(ItemToInsurePanel __instance)
    {
        if (!InsuranceMoney.Any(__instance._insurance)) return;
        InsuranceMoney.SetSign(__instance._itemPriceLabel, InsuranceMoney.Of(__instance._insurance));
    }
}
