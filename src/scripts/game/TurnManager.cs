using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;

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

    public int Round { get; private set; } = 1;
    public int? ActivePlayerId => _index < 0 ? null : _order[_index];
    public bool HasMoved { get; private set; }
    public bool HasCast { get; private set; }

    public bool IsWriting { get; private set; }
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
        Advance();
    }

    private bool CanAct(int playerId) =>
        ActivePlayerId == playerId && !IsWriting && TurnSecondsLeft > 0 && _canPlay(playerId);

    public bool CanMove(int playerId) => !HasMoved && CanAct(playerId);
    public bool CanCast(int playerId) => !HasCast && CanAct(playerId);

    public bool TryStartChallenge(int playerId)
    {
        if (!CanCast(playerId)) return false;
        _turnBudget = TurnSecondsLeft;
        IsWriting = true;
        _clock.Restart();
        return true;
    }

    public void FinishChallenge(bool spent)
    {
        HasCast = spent;
        IsWriting = false;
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

    private void Advance()
    {
        IsWriting = false;
        _clock.Reset();
        _turnBudget = 0;
        HasMoved = false;
        HasCast = false;

        // Не больше одного обхода, даже если выбыли все игроки.
        for (int step = 1; step <= _order.Length; step++)
        {
            int next = (_index + step) % _order.Length;
            bool newRound = next <= _index;
            if (newRound && Round >= _maxRound) break;
            if (!_canPlay(_order[next])) continue;

            if (newRound) Round++;
            _index = next;
            _turnBudget = _timePerTurn;
            _clock.Start();
            return;
        }

        _index = -1;
    }
}
