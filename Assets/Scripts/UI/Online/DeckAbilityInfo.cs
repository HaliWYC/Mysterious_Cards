using System;
using System.Collections.Generic;
using System.Linq;
using Mysterious_Cards.Ability;
using Mysterious_Cards.Cards;
using UnityEngine;

internal sealed class DeckAbilityInfo
{
    internal string Id, Name, Cost, Description;
    internal Sprite Artwork;
    internal DeckArchiveEntry Archive;
    internal string[] RelatedIds = Array.Empty<string>();

    internal static DeckAbilityInfo[] Read(CombatSetup_SO setup, CombatText terms, SequenceData_SO promotion = null)
    {
        var sequence = promotion ? promotion : setup.p1Hero.sequence;
        // 只有起始能力对应存档索引。晋升候选必须全部展示，与对局内晋升面板顺序一致。
        var ids = (setup.p1Hero.entryIds ?? Array.Empty<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToArray();
        var portrait = sequence && sequence.Artwork ? sequence.Artwork : setup.heroArtwork;
        if (!promotion && ids.Length == 0)
            return new[] { new DeckAbilityInfo { Id = "", Name = "无能力", Cost = "", Description = "", Artwork = portrait } };

        IReadOnlyList<AbilityDefinition> entries = promotion ? DefinitionBuilder.BuildSequenceAbilities(sequence) :
            DefinitionBuilder.BuildStartingAbilities(sequence, ids);
        var links = Resources.Load<DeckAbilityLinks>(nameof(DeckAbilityLinks));
        return entries.Select(entry =>
        {
            var binding = sequence.Candidates.First(a => a.EntryId == entry.EntryId);
            var (text, success, failure) = terms.AbilityDescription(binding, entry);
            var body = CardEffectText.WithOutcomes(terms, text, success, failure);
            var description = new CardEffectText.Skill(terms, entry, body).Line;
            string restrictions = "";
            if (entry.IsScry)
            {
                string progress = entry.IsDream
                    ? string.Format(terms.Text("test.dreamProgress"), entry.Effects[0].Amount)
                    : terms.Text("test.scryProgressRule");
                description += "\n" + terms.Text("test.digestionProgress") + terms.EffectSeparator + progress;
                restrictions = "\n\n" + (entry.IsDream ? terms.Text("test.dreamActive") :
                    terms.Text("test.scryLock") + "\n" + terms.Text("test.scryOnce"));
            }

            // 只借用关联档案的立绘，其费用、效果和关键词不参与能力预览。
            string artId = entry.EntryId switch
            {
                "readHand" => "insight",
                "pendulum" => "veil",
                "dream" => "pact",
                "agile" => "roll",
                "cardThrow" => "lightKnife",
                "crisisSense" => "dangerRehearsal",
                _ => null
            };
            var art = setup.cards?.FirstOrDefault(c => c && c.CardId == artId && c.Artwork);
            var artwork = art ? art.Artwork : portrait;
            return new DeckAbilityInfo
            {
                Id = entry.EntryId,
                Name = terms.AbilityName(entry),
                Cost = terms.Cost(entry.Cost, entry.ChargeCost),
                Description = description,
                Artwork = artwork,
                RelatedIds = links ? links.For(sequence, entry.EntryId, setup.cards) : Array.Empty<string>(),
                Archive = new DeckArchiveEntry(terms, sequence, entry, binding, description + restrictions, artwork)
            };
        }).ToArray();
    }
}
