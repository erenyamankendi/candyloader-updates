using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;
using CandyLoader.Net;
using Il2CppScheduleOne.Quests;

namespace CandyLoader.Guide.Game;

/// <summary>The open lines of the active quests. A customer's order is a quest to the game too, but not here.</summary>
internal sealed class ScheduleQuests : IQuestReader
{
    public IReadOnlyList<QuestLine> Read()
    {
        var lines = new List<QuestLine>();
        try
        {
            var quests = Quest.ActiveQuests;
            for (int i = 0; quests != null && i < quests.Count; i++)
            {
                var quest = quests[i];
                if (quest == null || quest.State != EQuestState.Active || quest.TryCast<Contract>() != null || quest.Entries == null) continue;
                for (int k = 0; k < quest.Entries.Count; k++)
                {
                    var entry = quest.Entries[k];
                    if (entry != null && entry.State == EQuestState.Active) lines.Add(new QuestLine(NetRuntime.Clean(quest.title), entry.EntryTitle ?? ""));
                }
            }
        }
        catch (Exception e) { NetRuntime.ErrorOnce("rehber görevleri", e); }
        return lines;
    }
}
