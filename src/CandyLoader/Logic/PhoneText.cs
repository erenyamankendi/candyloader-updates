#nullable enable
using System;
using System.Globalization;

namespace CandyLoader.Logic;

/// <summary>Turkish texts and number formats of the phone app. No game references.</summary>
public static class PhoneText
{
    private static readonly string[] Days =
        { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };

    /// <summary>"1.000": MelonLoader runs without cultures, so the separator is swapped by hand.</summary>
    public static string Amount(long amount) =>
        amount.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');

    public static string Money(long amount) => (amount < 0 ? "−" : "") + Amount(Math.Abs(amount)) + " $";

    public static string Net(long amount) => (amount > 0 ? "+" : "") + Money(amount);

    /// <summary>"1,4×"; empty for a slot off the table.</summary>
    public static string Times(int slot)
    {
        string text = PlinkoNet.MultiplierText(slot);
        return text.Length == 0 ? "" : text.Substring(1) + "×";
    }

    public static string Percent(double value) =>
        "%" + value.ToString("0.00##", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>The phone's status bar. The game counts days from Monday = 0.</summary>
    public static string Clock(int time24, int day) =>
        $"{time24 / 100:00}.{time24 % 100:00}  " + (day >= 0 && day < Days.Length ? Days[day] : "");

    private static readonly string[] Months =
        { "Oca", "Şub", "Mar", "Nis", "May", "Haz", "Tem", "Ağu", "Eyl", "Eki", "Kas", "Ara" };

    /// <summary>"6 sa 40 dk".</summary>
    public static string Span(long seconds)
    {
        long minutes = seconds / 60;
        return minutes < 1 ? "1 dk'dan az" : minutes < 60 ? minutes + " dk"
            : minutes / 60 + " sa" + (minutes % 60 == 0 ? "" : " " + minutes % 60 + " dk");
    }

    /// <summary>What is left of a ban: "59 dk kaldı", "23 sa kaldı", "Süresiz".</summary>
    public static string Left(DateTime? until, DateTime now)
    {
        if (until == null) return "Süresiz";
        long minutes = Math.Max(1, (long)Math.Ceiling((until.Value - now).TotalMinutes));
        return (minutes >= 1440 ? minutes / 1440 + " gün" : minutes >= 60 ? minutes / 60 + " sa" : minutes + " dk") + " kaldı";
    }

    /// <summary>"20 Ara 2026".</summary>
    public static string Date(DateTime day) => $"{day.Day} {Months[day.Month - 1]} {day.Year}";

    /// <summary>"Bugün 23.41", "Dün 21.05", "20 Ara 19.30". Both in local time.</summary>
    public static string When(DateTime then, DateTime now)
    {
        int days = (now.Date - then.Date).Days;
        return (days == 0 ? "Bugün" : days == 1 ? "Dün" : then.Day + " " + Months[then.Month - 1]) + $" {then.Hour:00}.{then.Minute:00}";
    }

    public static string Shorten(string text, int most) =>
        text.Length <= most ? text : text.Substring(0, most - 1).TrimEnd() + "…";

    /// <summary>PlinkoModule speaks English on the board; the phone is Turkish. Unknown texts pass unchanged.</summary>
    public static string Plinko(string text)
    {
        const string declined = "Declined: ";
        if (text.StartsWith(declined, StringComparison.Ordinal)) return Plinko(text.Substring(declined.Length));
        return text switch
        {
            "Saved." => "Kaydedildi",
            "Applied." => "Uygulandı",
            "No change needed." => "Zaten böyle",
            "Request sent." => "İstek gönderildi",
            "Load a save to play." or "Load a save to configure." => "Önce bir kayıt yüklenmeli.",
            "You do not have permission." => "Bunu yapma yetkin yok.",
            "You cannot change this now." => "Bunu şimdi değiştiremezsin.",
            "Request could not be sent." => "İstek gönderilemedi.",
            "Wait for the current round to finish." => "Önce süren turun bitmesini bekle.",
            "Setting could not be applied." => "Ayar uygulanamadı.",
            "No cabinet location found. Try while standing in the world." => "Yer bulunamadı. Ayakta dururken dene.",
            "Plinko failed. See the log." => "Plinko hata verdi, ayrıntı günlükte.",
            _ => text
        };
    }
}
