// SpellText.cs
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WizardBattle.Game;

public static class SpellText
{
    // Срезаем # (маркеры шаблона), ё→е, регистр, схлопываем пробелы.
    public static string Normalize(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var result = s.Trim().ToLowerInvariant()
            .Replace('ё', 'е')
            .Replace("#", "");
        return Regex.Replace(result, @"\s+", " ");
    }
}