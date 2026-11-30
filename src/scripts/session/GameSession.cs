using System;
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

    public void BeginPreparation()
    {
        Draft = new LessonDraft();
        Lesson = null;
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
    }

    public void EndSession()
    {
        Draft = null;
        Lesson = null;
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
