using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BoardGameFramework
{
    // ---------- Core Abstractions ----------
    public interface IMove
    {
        string Description { get; }
        string PlayerId { get; }
    }

    public interface IRuleSet<TBoard, TMove>
        where TBoard : GameBoard<TMove>
        where TMove : IMove
    {
        IEnumerable<TMove> GetAvailableMoves(TBoard board, Player player);
        bool IsValidMove(TBoard board, Player player, TMove move, out string? reason);
        void ApplyMove(TBoard board, Player player, TMove move);
        bool IsTerminal(TBoard board, out GameResult result);
        void Rehydrate(TBoard board);
    }

    public record GameResult(bool IsFinished, string? WinnerPlayerId = null, string Message = "");

    public interface IGameSnapshot
    {
        string BoardPayload { get; }
        Dictionary<string, int> Scores { get; }
        Dictionary<string, string> Metadata { get; }
    }

    // ---------- Game Board ----------
    public abstract class GameBoard<TMove> where TMove : IMove
    {
        public abstract object GetSerializableState();
        public abstract void Reset();
        public abstract void LoadSerializableState(object state);
        public abstract string Render();
    }

    // ---------- Players ----------
    public abstract class Player
    {
        public string Id { get; }
        public string DisplayName { get; }
        public bool IsComputer { get; }

        protected Player(string id, string displayName, bool isComputer)
        {
            Id = id;
            DisplayName = displayName;
            IsComputer = isComputer;
        }

        /// <summary>Obtain the next move (e.g., from UI, CLI, or AI). Must return a legal move.</summary>
        public abstract Task<TMove> GetMoveAsync<TBoard, TMove>(TBoard board, IRuleSet<TBoard, TMove> rules, CancellationToken ct)
            where TBoard : GameBoard<TMove>
            where TMove : IMove;
    }

    // ---------- History (Undo/Redo) ----------
    public class GameHistory<TBoard, TMove>
        where TBoard : GameBoard<TMove>
        where TMove : IMove
    {
        private readonly Stack<(TMove move, object boardSnapshot, string playerId)> _undo = new();
        private readonly Stack<(TMove move, object boardSnapshot, string playerId)> _redo = new();

        public void RecordBeforeMove(TBoard board, Player player, TMove move)
        {
            _redo.Clear();
            _undo.Push((move, board.GetSerializableState(), player.Id));
        }

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        public bool Undo(TBoard board, out string? playerId, out TMove? moveUndone)
        {
            if (!CanUndo)
            {
                playerId = null; moveUndone = default;
                return false;
            }
            var (move, snapshot, pid) = _undo.Pop();
            _redo.Push((move, board.GetSerializableState(), pid));
            board.LoadSerializableState(snapshot);
            playerId = pid; moveUndone = move;
            return true;
        }

        public bool Redo(TBoard board, IRuleSet<TBoard, TMove> rules, out string? playerId, out TMove? moveRedone)
        {
            if (!CanRedo)
            {
                playerId = null; moveRedone = default;
                return false;
            }
            var (move, snapshot, pid) = _redo.Pop();
            rules.ApplyMove(board, new ShadowPlayer(pid), move);
            _undo.Push((move, snapshot, pid));
            playerId = pid; moveRedone = move;
            return true;
        }

        public void Clear() { _undo.Clear(); _redo.Clear(); }

        private sealed class ShadowPlayer : Player
        {
            public ShadowPlayer(string id) : base(id, id, isComputer: true) { }
            public override Task<TMove> GetMoveAsync<TBoard2, TMove>(TBoard2 board, IRuleSet<TBoard2, TMove> rules, CancellationToken ct)
                => throw new NotSupportedException("ShadowPlayer doesn't generate moves.");
        }
    }

    // ---------- Help Directory ----------
    public class HelpDirectory
    {
        private readonly Dictionary<string, (string summary, string example)> _commands = new(StringComparer.OrdinalIgnoreCase);

        public void Register(string command, string summary, string exampleUsage)
            => _commands[command] = (summary, exampleUsage);

        public IEnumerable<(string Command, string Summary, string Example)> ListAll()
            => _commands.Select(kv => (kv.Key, kv.Value.summary, kv.Value.example));

        public string Render()
        {
            var lines = new List<string> { "Available Commands:" };
            foreach (var (cmd, sum, ex) in ListAll())
                lines.Add($"- {cmd}: {sum}\n  e.g. {ex}");
            return string.Join(Environment.NewLine, lines);
        }
    }

    // ---------- Storage ----------
    public class GameStorage<TBoard, TMove>
        where TBoard : GameBoard<TMove>
        where TMove : IMove
    {
        public class SavePackage : IGameSnapshot
        {
            public string BoardPayload { get; init; } = "";
            public Dictionary<string, int> Scores { get; init; } = new();
            public List<(string PlayerId, string MoveDescription)> Moves { get; init; } = new();
            public Dictionary<string, string> Metadata { get; init; } = new();
        }

        public string Save(TBoard board, Dictionary<string, int> scores, IEnumerable<(string PlayerId, TMove Move)> appliedMoves, Dictionary<string, string>? metadata = null)
        {
            var payload = JsonSerializer.Serialize(board.GetSerializableState());
            var pkg = new SavePackage
            {
                BoardPayload = payload,
                Scores = scores.ToDictionary(kv => kv.Key, kv => kv.Value),
                Moves = appliedMoves.Select(m => (m.PlayerId, m.Move.Description)).ToList(),
                Metadata = metadata ?? new()
            };
            return JsonSerializer.Serialize(pkg, new JsonSerializerOptions { WriteIndented = true });
        }

        public SavePackage Load(string json) => JsonSerializer.Deserialize<SavePackage>(json)
            ?? throw new InvalidOperationException("Invalid save data.");

        public void RestoreBoard(TBoard board, SavePackage pkg)
        {
            var state = JsonSerializer.Deserialize<object>(pkg.BoardPayload)
                ?? throw new InvalidOperationException("Invalid board payload.");
            board.LoadSerializableState(state);
        }
    }

    // ---------- Controller ----------
    public class GameController<TBoard, TMove>
        where TBoard : GameBoard<TMove>
        where TMove : IMove
    {
        private readonly TBoard _board;
        private readonly IRuleSet<TBoard, TMove> _rules;
        private readonly List<Player> _players;
        private readonly IEnumerator<Player> _turns;
        private readonly HelpDirectory _help;
        private readonly GameHistory<TBoard, TMove> _history;

        public bool AutoRender { get; set; } = true;

        public IReadOnlyDictionary<string, int> Scores => _scores;
        private readonly Dictionary<string, int> _scores = new();

        public GameController(TBoard board, IRuleSet<TBoard, TMove> rules, IEnumerable<Player> players, HelpDirectory help)
        {
            _board = board;
            _rules = rules;
            _players = players.ToList();
            _help = help;
            _history = new GameHistory<TBoard, TMove>();
            _turns = _players.Circle().GetEnumerator();
            foreach (var p in _players) _scores[p.Id] = 0;
        }

        public string ShowHelp() => _help.Render();
        public string RenderBoard() => _board.Render();

        public async Task<GameResult> RunAsync(CancellationToken ct = default)
        {
            _rules.Rehydrate(_board);
            Console.WriteLine(_board.Render());

            while (true)
            {
                if (_rules.IsTerminal(_board, out var result))
                {
                    Announce(result);
                    return result;
                }

                _turns.MoveNext();
                var current = _turns.Current;
                var legal = _rules.GetAvailableMoves(_board, current).ToList();

                if (!legal.Any())
                {
                    if (_rules.IsTerminal(_board, out result))
                    {
                        Announce(result);
                        return result;
                    }
                    continue;
                }

                var move = await current.GetMoveAsync(_board, _rules, ct);

                if (!_rules.IsValidMove(_board, current, move, out var reason))
                    throw new InvalidOperationException($"Invalid move by {current.DisplayName}: {reason ?? "no reason provided"}");

                _history.RecordBeforeMove(_board, current, move);
                _rules.ApplyMove(_board, current, move);

                if (AutoRender)
                {
                    Console.WriteLine();
                    Console.WriteLine(_board.Render());
                }
            }
        }

        public bool Undo(out string? playerId, out TMove? move) => _history.Undo(_board, out playerId, out move);
        public bool Redo(out string? playerId, out TMove? move) => _history.Redo(_board, _rules, out playerId, out move);

        public void Reset()
        {
            _board.Reset();
            _history.Clear();
            foreach (var k in _scores.Keys.ToList()) _scores[k] = 0;
            _rules.Rehydrate(_board);
        }

        public string Save(GameStorage<TBoard, TMove> storage, Dictionary<string, string>? metadata = null, IEnumerable<(string PlayerId, TMove Move)>? appliedMoves = null)
        {
            var moves = appliedMoves ?? Enumerable.Empty<(string, TMove)>();
            return storage.Save(_board, _scores, moves, metadata);
        }

        public void Load(GameStorage<TBoard, TMove> storage, string jsonSave)
        {
            var pkg = storage.Load(jsonSave);
            storage.RestoreBoard(_board, pkg);
            foreach (var k in _scores.Keys.ToList()) _scores[k] = 0;
            foreach (var kv in pkg.Scores) _scores[kv.Key] = kv.Value;
            _history.Clear();
            _rules.Rehydrate(_board);
        }

        private void Announce(GameResult result)
        {
            if (!result.IsFinished)
            {
                Console.WriteLine("Game ended without a result.");
                return;
            }
            if (result.WinnerPlayerId is { } winner && _scores.ContainsKey(winner))
                _scores[winner] += 1;

            Console.WriteLine(string.IsNullOrWhiteSpace(result.Message)
                ? (result.WinnerPlayerId is null ? "Draw!" : $"Winner: {result.WinnerPlayerId}")
                : result.Message);
        }
    }

    // ---------- Utilities ----------
    internal static class EnumerableExtensions
    {
        public static IEnumerable<T> Circle<T>(this IEnumerable<T> src)
        {
            var list = src.ToList();
            if (list.Count == 0) yield break;
            int i = 0;
            while (true)
            {
                yield return list[i];
                i = (i + 1) % list.Count;
            }
        }
    }
}