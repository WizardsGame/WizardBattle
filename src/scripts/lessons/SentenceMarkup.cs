using System;
using System.Collections.Generic;

namespace WizardBattle.Lessons;

public static class SentenceMarkup
{
    public const string BlankMarker = "##";
    public const int MaxSentenceLength = 4096;

    // Эталон уже прошёл TryValidate. Каждый ответ занимает нечётный сегмент.
    public static string Mask(string reference)
    {
        var segments = reference.Split('#');
        for (int i = 1; i < segments.Length; i += 2)
            segments[i] = string.Empty;

        return string.Join('#', segments);
    }

    public static bool TryFill(string maskedSentence, IReadOnlyList<string> answers, out string sentence)
    {
        sentence = null;
        var segments = maskedSentence.Split(BlankMarker, StringSplitOptions.None);
        if (answers.Count == 0 || segments.Length != answers.Count + 1)
            return false;

        var parts = new string[segments.Length + answers.Count];
        parts[0] = segments[0];
        for (int i = 0; i < answers.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(answers[i]) || answers[i].Contains('#')) return false;
            parts[2 * i + 1] = $"#{answers[i]}#";
            parts[2 * i + 2] = segments[i + 1];
        }

        var filled = string.Concat(parts);
        if (filled.Length > MaxSentenceLength) return false;
        sentence = filled;
        return true;
    }

    // Проверяет эталон, заданный хостом.
    public static bool TryValidate(string sentence, out string error)
    {
        if (string.IsNullOrWhiteSpace(sentence))
        {
            error = "Введите предложение.";
            return false;
        }

        if (sentence.Length > MaxSentenceLength)
        {
            error = $"Предложение не должно превышать {MaxSentenceLength} символов.";
            return false;
        }

        bool insideAnswer = false;
        bool answerHasText = false;
        bool hasCompletedPair = false;

        foreach (char character in sentence)
        {
            if (character != '#')
            {
                if (insideAnswer && !char.IsWhiteSpace(character))
                    answerHasText = true;

                continue;
            }

            if (!insideAnswer)
            {
                insideAnswer = true;
                answerHasText = false;
                continue;
            }

            if (!answerHasText)
            {
                error = "Между парой # должен быть ответ. Пустые ## и ответы из пробелов недопустимы.";
                return false;
            }

            insideAnswer = false;
            hasCompletedPair = true;
        }

        if (insideAnswer)
        {
            error = "Не закрыт тег #: добавьте вторую решётку после ответа.";
            return false;
        }

        if (!hasCompletedPair)
        {
            error = "Выделите хотя бы один ответ парой решёток: #ответ#.";
            return false;
        }

        error = null;
        return true;
    }
}
