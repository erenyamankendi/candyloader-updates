using System.Globalization;
using System.Text.RegularExpressions;

namespace CandyLoader.Logic;

// Presentation only. Keep the wire protocol, shared save formats and other
// CandyLoader screens unchanged, including errors received from older hosts.
internal static class PlinkoEnglish
{
    public static string Amount(int amount) => amount.ToString("N0", CultureInfo.InvariantCulture);
    public static string Multiplier(int slot) => PlinkoNet.MultiplierText(slot).Replace(',', '.');

    public static string Message(string text)
    {
        if (text.StartsWith("Declined: "))
            return "Declined: " + Message(text.Substring(10));
        var translated = text switch
        {
            PlinkoNet.OddsChanged => "Odds changed. Review them and try again.",
            PlinkoNet.InvalidOdds => "Enter 13 weights from 0 to 10,000, with at least one positive weight.",
            PlinkoNet.InvalidLimits => "Invalid stake limit.",
            PlinkoNet.InvalidBet => "Invalid stake.",
            PlinkoNet.InvalidKiosk => "Invalid cabinet location.",
            "Önceki topun inmesini bekle." => "Wait for the current round to finish.",
            "En düşük bahis en az 1 olmalı." => "The minimum stake must be at least 1.",
            "En yüksek bahis en çok 1.000.000 olabilir." => "The maximum stake is 1,000,000.", // from an older host
            "En yüksek bahis en çok 100.000.000 olabilir." => "The maximum stake is 100,000,000.",
            "En düşük bahis en yüksek bahisten büyük olamaz." => "The minimum stake cannot exceed the maximum.",
            "Lütfen yalnızca tam sayı gir." => "Enter whole numbers only.",
            "Oturumda uygulandı. İlk kayıt denemesi başarısız." => "Applied to the session. The first save attempt failed.",
            "Kaydedildi." => "Saved.",
            "Bunu yapma yetkin yok." or "Bunu değiştirme yetkin yok." => "You do not have permission.",
            _ => text
        };
        if (translated != text) return translated;
        translated = Regex.Replace(text, @"^Bahis (\d+) ile (\d+) arasında olmalı\.$", "Stake must be between $1 and $2.");
        return Regex.Replace(translated, @"^Top başına en az (\d+), toplam en fazla (\d+)\.$", "Min per ball $1, max per round $2.");
    }
}
