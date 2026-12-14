using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using WizardBattle.Lessons;

namespace WizardBattle.Game;

// Порядок фиксируем один раз. Перед каждым ходом проверяем, кто ещё может ходить.
internal sealed class TurnManager
{
    private readonly int[] _order;
    private readonly int _maxRound;
    private readonly Func<int, bool> _canPlay;
    private readonly Stopwatch _clock = new();
    private readonly int _timePerTurn;
    private readonly int _timeToWrite;
    private double _turnBudget;
    private int _index = -1;

    public int Round { get; private set; }
    public int? ActivePlayerId => _index < 0 ? null : _order[_index];
    public bool HasMoved { get; private set; }
    public bool HasCast { get; private set; }

    public CastRequest? Challenge { get; private set; }
    public bool IsWriting => Challenge.HasValue;
    public double TurnSecondsLeft => IsWriting ? _turnBudget : Math.Max(0, _turnBudget - _clock.Elapsed.TotalSeconds);
    public double WriteSecondsLeft => IsWriting ? Math.Max(0, _timeToWrite - _clock.Elapsed.TotalSeconds) : 0;

    public TurnManager(IEnumerable<int> players, int maxRound, int timePerTurn, int timeToWrite,
        Func<int, bool> canPlay)
    {
        _order = players.ToArray();
        _maxRound = maxRound;
        _timePerTurn = timePerTurn;
        _timeToWrite = timeToWrite;
        _canPlay = canPlay;
    }

    public void Start()
    {
        if (Round != 0) return;
        Round = 1;
        Advance();
    }

    private bool CanAct(int playerId) =>
        ActivePlayerId == playerId && !IsWriting && TurnSecondsLeft > 0 && _canPlay(playerId);

    public bool CanMove(int playerId) => !HasMoved && CanAct(playerId);
    public bool CanCast(int playerId) => !HasCast && CanAct(playerId);

    public bool TryStartChallenge(int playerId, CastRequest request)
    {
        if (!CanCast(playerId)) return false;
        _turnBudget = TurnSecondsLeft;
        Challenge = request;
        _clock.Restart();
        return true;
    }

    public bool TryUpdateAnswer(int playerId, string challengeId, string sentence)
    {
        if (ActivePlayerId != playerId || !_canPlay(playerId) || Challenge is not { } request ||
            request.ChallengeId != challengeId || WriteSecondsLeft <= 0 ||
            sentence == null || sentence.Length > SentenceMarkup.MaxSentenceLength) return false;

        Challenge = request with { SubmittedSentence = sentence };
        return true;
    }

    public void FinishChallenge(bool spent)
    {
        HasCast = spent;
        Challenge = null;
        _clock.Restart();
    }

    public void RecordMove() => HasMoved = true;

    public bool TryEndTurn(int playerId)
    {
        if (!CanAct(playerId)) return false;
        Advance();
        return true;
    }

    public bool TryExpireTurn()
    {
        if (ActivePlayerId == null || IsWriting || TurnSecondsLeft > 0) return false;
        Advance();
        return true;
    }

    public bool SkipUnavailablePlayer()
    {
        if (ActivePlayerId is not int id || _canPlay(id)) return false;
        Advance();
        return true;
    }

    public void Stop()
    {
        Challenge = null;
        _clock.Reset();
        _turnBudget = 0;
        HasMoved = false;
        HasCast = false;
        _index = -1;
    }

    private void Advance()
    {
        int previous = _index;
        Stop();

        // Не больше одного обхода, даже если выбыли все игроки.
        for (int step = 1; step <= _order.Length; step++)
        {
            int next = (previous + step) % _order.Length;
            bool newRound = next <= previous;
            if (newRound && Round >= _maxRound) break;
            if (!_canPlay(_order[next])) continue;

            if (newRound) Round++;
            _index = next;
            _turnBudget = _timePerTurn;
            _clock.Start();
            return;
        }
    }
}
