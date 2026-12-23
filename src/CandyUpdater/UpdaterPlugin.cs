#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using CandyUpdater;
using CandyUpdater.Logic;
using MelonLoader;
using MelonLoader.InternalUtils;
using MelonLoader.Utils;

[assembly: MelonInfo(typeof(UpdaterPlugin), "Candy Güncelleyici", "1.0.0", "Candy")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace CandyUpdater;

/// <summary>MelonLoader reads the Mods folder after this has run, so a new version works without a restart.</summary>
public sealed class UpdaterPlugin : MelonPlugin
{
    public override void OnPreInitialization()
    {
        try
        {
            string mod = Path.Combine(MelonEnvironment.ModsDirectory, "CandyLoader.dll");
            string work = Path.Combine(MelonEnvironment.UserDataDirectory, "CandyLoader", "Guncelleme");
            // For trying a release before it is published. It still has to carry the owner's signature.
            string? trial = Environment.GetEnvironmentVariable("CANDY_UPDATE_URL");
            using var feed = new HttpFeed(string.IsNullOrEmpty(trial) ? Channel.Url : trial);
            string? installed = File.Exists(mod) ? FileVersionInfo.GetVersionInfo(mod).ProductVersion : null;
            new Updater(feed, Convert.FromBase64String(Channel.PublicKey), mod, work, LoggerInstance.Msg)
                .Run(UnityInformationHandler.GameVersion ?? "", installed);
        }
        catch (Exception e)
        {
            LoggerInstance.Warning("Güncelleyici çalışmadı (" + e.GetType().Name + "). Eldeki sürümle devam.");
        }
    }
}
