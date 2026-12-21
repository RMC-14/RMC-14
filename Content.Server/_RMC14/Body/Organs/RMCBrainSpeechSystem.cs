using System.Text.RegularExpressions;
using Content.Server.Chat.Systems;
using Content.Server.Speech;
using Content.Server.Speech.Components;
using Content.Server.Speech.EntitySystems;
using Content.Server.Speech.Prototypes;
using Content.Shared._RMC14.Body.Organs;
using Content.Shared._RMC14.Megaphone;
using Content.Shared.Chat;
using Content.Shared.Random.Helpers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._RMC14.Body.Organs;

public sealed partial class RMCBrainSpeechSystem : EntitySystem
{
    [Dependency] private RMCOrganSystem _organ = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ReplacementAccentSystem _replacementAccent = default!;

    // stutters the first letter of a word or its th ch or sh
    private static readonly Regex StutterRegex = new(@"^(\W*)([TtCcSs][Hh]|\w)(\w*)(\W*)$");

    private readonly Dictionary<RMCBrainSpeechEffect, float> _effects = new();
    private readonly List<int> _stutterWords = new();
    private readonly List<(char From, char To)> _letterSwaps = new();
    private readonly List<ProtoId<ReplacementAccentPrototype>> _accents = new();

    private EntityQuery<ReplacementAccentComponent> _accentQuery;
    private EntityQuery<RMCBrainSpeechVerbComponent> _verbQuery;

    public override void Initialize()
    {
        _accentQuery = GetEntityQuery<ReplacementAccentComponent>();
        _verbQuery = GetEntityQuery<RMCBrainSpeechVerbComponent>();

        // before accents so your own accent still applies to whatever comes out
        SubscribeLocalEvent<TransformSpeechEvent>(OnTransformSpeech, before: [typeof(AccentSystem)]);
        SubscribeLocalEvent<RMCBrainSpeechVerbComponent, TransformSpeakerNameEvent>(OnTransformSpeakerName);
    }

    private void OnTransformSpeech(TransformSpeechEvent args)
    {
        if (_verbQuery.TryComp(args.Sender, out var lastVerb))
            lastVerb.Verb = null;

        if (!_organ.TryGetOrgan<RMCBrainSpeechComponent>(args.Sender, out var brain))
            return;

        var (_, speech, organ) = brain.Value;
        if (organ.Damage < speech.MinDamage)
            return;

        _effects.Clear();
        foreach (var (effect, weight) in speech.Effects)
        {
            if (weight > 0)
                _effects[effect] = weight;
        }

        while (_random.TryPickAndTake(_effects, out var effect))
        {
            var message = effect switch
            {
                RMCBrainSpeechEffect.Stutter => Stutter(args.Message, speech.StutterWordChance),
                RMCBrainSpeechEffect.Phrase when speech.Phrases is { } phrases => _random.Pick(_prototype.Index(phrases)),
                RMCBrainSpeechEffect.LetterSwap => SwapLetter(args.Message, speech.LetterSwaps),
                RMCBrainSpeechEffect.Accent => Accentuate(args.Sender, args.Message, speech.Accents),
                _ => args.Message,
            };

            if (message == args.Message)
                continue;

            args.Message = message;

            // the megaphone keeps its own verb
            if (effect == RMCBrainSpeechEffect.Stutter && !HasComp<RMCMegaphoneUserComponent>(args.Sender))
                EnsureComp<RMCBrainSpeechVerbComponent>(args.Sender).Verb = speech.StutterVerb;

            return;
        }
    }

    private string Stutter(string message, float wordChance)
    {
        var words = message.Split(' ');
        _stutterWords.Clear();
        for (var i = 0; i < words.Length; i++)
        {
            if (words[i].Length > 1 && StutterRegex.IsMatch(words[i]))
                _stutterWords.Add(i);
        }

        if (_stutterWords.Count == 0)
            return message;

        var first = _random.PickAndTake(_stutterWords);
        words[first] = StutterRegex.Replace(words[first], "$1$2-$2$3$4");
        foreach (var i in _stutterWords)
        {
            if (_random.Prob(wordChance))
                words[i] = StutterRegex.Replace(words[i], "$1$2-$2$3$4");
        }

        return string.Join(' ', words);
    }

    private string SwapLetter(string message, Dictionary<char, char> swaps)
    {
        _letterSwaps.Clear();
        foreach (var (from, to) in swaps)
        {
            if (message.Contains(from, StringComparison.OrdinalIgnoreCase))
                _letterSwaps.Add((from, to));
        }

        if (_letterSwaps.Count == 0)
            return message;

        var swap = _random.Pick(_letterSwaps);
        return message
            .Replace(char.ToLowerInvariant(swap.From), char.ToLowerInvariant(swap.To))
            .Replace(char.ToUpperInvariant(swap.From), char.ToUpperInvariant(swap.To));
    }

    private string Accentuate(EntityUid sender, string message, List<ProtoId<ReplacementAccentPrototype>> accents)
    {
        // your own accent goes on top anyway so rolling it would change nothing
        var ownAccent = _accentQuery.CompOrNull(sender)?.Accent;
        _accents.Clear();
        foreach (var accent in accents)
        {
            if (accent != ownAccent)
                _accents.Add(accent);
        }

        while (_accents.Count > 0)
        {
            var accented = _replacementAccent.ApplyReplacements(message, _random.PickAndTake(_accents));
            if (accented != message)
                return accented;
        }

        return message;
    }

    private void OnTransformSpeakerName(Entity<RMCBrainSpeechVerbComponent> ent, ref TransformSpeakerNameEvent args)
    {
        if (ent.Comp.Verb is { } verb)
            args.SpeechVerb = verb;
    }
}
