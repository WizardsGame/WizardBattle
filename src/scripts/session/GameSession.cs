using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;
using System.Collections.Generic;
using WizardBattle.Game;
using WizardBattle.Lessons;

namespace WizardBattle.Session;

// Autoload: сохраняет материал при переключении экранов.
public partial class GameSession : Node
{
    public LessonDraft Draft { get; private set; }

    public SessionLesson Lesson { get; private set; }

    public bool IsHost { get; private set; } = true;
    public string LobbyTitle { get; private set; } = "Лобби";
    public LobbySettings Settings { get; private set; } = new();
    public LobbySettings MatchSettings { get; private set; }

    private readonly Dictionary<int, string> _players = new();
    public IReadOnlyDictionary<int, string> Players { get; }
    public event Action PlayersChanged;

    public GameSession()
    {
        Players = new ReadOnlyDictionary<int, string>(_players);
    }

    public void BeginPreparation()
    {
        EndSession();
        Draft = new LessonDraft();
    }

    public void BeginPlayerWaiting()
    {
        EndSession();
        IsHost = false;
    }

    // Сетевой слой передаёт сюда только игроков без хоста.
    public bool TryAddPlayer(int playerId, string name)
    {
        if (MatchSettings != null || _players.Count >= Settings.MaxPlayer ||
            string.IsNullOrWhiteSpace(name) || !_players.TryAdd(playerId, name))
            return false;

        PlayersChanged?.Invoke();
        return true;
    }

    public void RemovePlayer(int playerId)
    {
        if (_players.Remove(playerId))
            PlayersChanged?.Invoke();
    }

    public bool TrySetLobbySettings(LobbySettings settings)
    {
        if (!IsHost || MatchSettings != null || settings is null ||
            settings.PlayerSpeed < 1 || settings.TimePerTurn < 1 || settings.TimeToWrite < 1 ||
            settings.MaxRound < 1 || settings.MaxPlayer < 1 || settings.MaxPlayer < _players.Count)
            return false;

        Settings = settings;
        return true;
    }

    public void ReplaceDraft(LessonDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        Draft = draft;
        Lesson = null;
    }

    public void StartMatch()
    {
        if (Draft is null)
            throw new InvalidOperationException("Сначала начните подготовку учебного материала.");

        Lesson = new SessionLesson(Draft);
        MatchSettings = Settings;
    }

    public void EndSession()
    {
        Draft = null;
        Lesson = null;
        MatchSettings = null;
        Settings = new LobbySettings();
        IsHost = true;
        LobbyTitle = "Лобби";
        _players.Clear();
        PlayersChanged?.Invoke();
    }

    public Dictionary<string, Magic> BuildSpellbook(SpellRegistry registry)
    {
        var result = new Dictionary<string, Magic>(System.StringComparer.OrdinalIgnoreCase);
        if (Draft == null || registry == null) return result;

        foreach (var (sentence, spellId) in Draft.SpellIdBySentence)
        {
            var spell = registry.Get(spellId);
            if (spell == null)
            {
                GD.PushWarning($"Заклинание с id \"{spellId}\" не найдено в реестре.");
                continue;
            }
            result[SpellText.Normalize(sentence)] = spell;
        }

        return result;
    }
}
