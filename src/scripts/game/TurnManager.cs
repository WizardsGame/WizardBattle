using System;
using System.Collections.Generic;
using System.Linq;

namespace WizardBattle.Game;

// Порядок фиксируем один раз. Перед каждым ходом проверяем, кто ещё может ходить.
internal sealed class TurnManager
{
    private readonly int[] _order;
    private readonly int _maxRound;
    private readonly Func<int, bool> _canPlay;
    private int _index = -1;

    public int Round { get; private set; } = 1;
    public int? ActivePlayerId => _index < 0 ? null : _order[_index];
    public bool HasMoved { get; private set; }
    public bool HasCast { get; private set; }

    public TurnManager(IEnumerable<int> players, int maxRound, Func<int, bool> canPlay)
    {
        _order = players.ToArray();
        _maxRound = maxRound;
        _canPlay = canPlay;
        Advance();
    }

    public bool CanMove(int playerId) => ActivePlayerId == playerId && !HasMoved && _canPlay(playerId);
    public bool CanCast(int playerId) => ActivePlayerId == playerId && !HasCast && _canPlay(playerId);

    public void RecordMove() => HasMoved = true;
    public void RecordCast() => HasCast = true;

    public bool TryEndTurn(int playerId)
    {
        if (ActivePlayerId != playerId) return false;
        Advance();
        return true;
    }

    public bool SkipUnavailablePlayer() =>
        ActivePlayerId is int id && !_canPlay(id) && TryEndTurn(id);

    private void Advance()
    {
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
            return;
        }

        _index = -1;
    }
}
