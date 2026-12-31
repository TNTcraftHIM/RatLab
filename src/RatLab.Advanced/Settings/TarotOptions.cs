using BepInEx.Configuration;
using RatLab.API;

namespace RatLab.Advanced;

// 配置只保存房主指定的百分比。预览和开局使用同一份不可变分布。
internal sealed class TarotOptions
{
    private static TextTable Text => HostOptions.Text;
    private static readonly TarotCard[] Rare =
        { TarotCard.Hierophant, TarotCard.World, TarotCard.Death, TarotCard.Angel, TarotCard.Fool };
    private static readonly TarotCard[] Food =
        { TarotCard.Sun, TarotCard.Moon, TarotCard.WheelUp, TarotCard.WheelDown, TarotCard.Lovers };
    private static readonly TarotCard[] Moves =
        { TarotCard.HangedMan, TarotCard.Magician, TarotCard.Star, TarotCard.Devil, TarotCard.Tower };

    private readonly ConfigEntry<int>[] _entries = new ConfigEntry<int>[(int)TarotRules.Last];
    private readonly int[] _saved = new int[(int)TarotRules.Last];
    private TarotOdds _odds;
    private int _remaining, _automatic;
    private bool _valid;

    internal TarotOptions(ConfigFile config)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            var card = (TarotCard)(i + 1);
            var note = Text.Format("odds.cfg", Words.Cards[Words.CardKey(card)]);
            _entries[i] = config.Bind("Tarot", card.ToString(), TarotOdds.Auto,
                new ConfigDescription(note, new AcceptableValueRange<int>(TarotOdds.Auto, 100)));
        }
    }

    internal TarotOdds Snapshot()
    {
        bool changed = _odds == null;
        for (int i = 0; i < _entries.Length; i++)
        {
            int value = _entries[i].Value;
            changed |= _saved[i] != value;
            _saved[i] = value;
        }
        if (!changed)
            return _odds;

        _valid = TarotOdds.TryCreate(_saved, out _odds);
        _remaining = 100;
        _automatic = 0;
        foreach (int value in _saved)
            if (value == TarotOdds.Auto)
                _automatic++;
            else
                _remaining -= value;
        return _odds;
    }

    internal void Draw(Panel panel)
    {
        if (panel.Button(Text["odds.reset"]))
            foreach (var entry in _entries)
                if (entry.Value != TarotOdds.Auto)
                    entry.Value = TarotOdds.Auto;

        Snapshot();
        panel.Note(Text.Label(_valid ? "odds.help" : "odds.invalid"));
        panel.Page(Text, "page.odds-rare", DrawRare);
        panel.Page(Text, "page.odds-food", DrawFood);
        panel.Page(Text, "page.odds-move", DrawMoves);
    }

    private void DrawRare(Panel panel) => DrawGroup(panel, Rare);
    private void DrawFood(Panel panel) => DrawGroup(panel, Food);
    private void DrawMoves(Panel panel) => DrawGroup(panel, Moves);

    private void DrawGroup(Panel panel, TarotCard[] group)
    {
        var odds = Snapshot();
        if (!_valid)
        {
            panel.Note(Text.Label("odds.invalid"));
            return;
        }
        panel.Note(Text.Label("odds.free", _remaining));
        if (_automatic <= 1)
            panel.Note(Text.Label("odds.fixed"));
        foreach (var card in group)
        {
            int i = (int)card - 1;
            int current = odds[card];
            bool auto = _saved[i] == TarotOdds.Auto;
            // 最后一张自动牌精确承接余额。改动任何固定牌，都会即时重算余额。
            bool last = _automatic == 0 || auto && _automatic == 1;
            int max = auto ? _remaining : _remaining + current;
            var title = Words.Cards.Label(Words.CardKey(card));
            // 固定的牌把原票数当默认，交回默认数时放回自动分配；自动的牌传当前值，不算改过。
            int initial = auto ? current : TarotOdds.Default[card];
            int value = panel.Step(title, current, last ? current : 0, last ? current : max, 1, 1, initial);
            if (value != current)
                _entries[i].Value = !auto && value == initial ? TarotOdds.Auto : value;
            if (!auto && panel.Button(Text.Format("odds.release", title.ToString())))
                _entries[i].Value = TarotOdds.Auto;
        }
    }
}
