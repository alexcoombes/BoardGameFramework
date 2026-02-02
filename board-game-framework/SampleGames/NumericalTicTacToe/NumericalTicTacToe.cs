using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BoardGameFramework;

namespace SampleGames.NumericalTicTacToe
{
    // --- Move ---
    public record NumTTTMove(int Row, int Col, int Number, string PlayerId) : IMove
    {
        public string Description => $"r{Row}c{Col}={Number}";
    }

    // --- Board state ---
    public class NumTTTBoard : GameBoard<NumTTTMove>
    {
        // 0 means empty; otherwise the placed number 1..9
        private int[,] _grid = new int[3,3];

        public string NextPlayerId { get; set; } = "P1"; // default
        public string? LastPlayerId { get; set; } = null;

        public HashSet<int> RemainingOdd { get; private set; } = new(new[] {1,3,5,7,9});
        public HashSet<int> RemainingEven { get; private set; } = new(new[] {2,4,6,8});

        public int MoveCount { get; private set; } = 0;

        public override object GetSerializableState()
        {
            var arr = new int[3][];
            for (int r = 0; r < 3; r++)
            {
                arr[r] = new int[3];
                for (int c = 0; c < 3; c++) arr[r][c] = _grid[r,c];
            }
            return new SerializableState
            {
                Grid = arr,
                NextPlayerId = NextPlayerId,
                LastPlayerId = LastPlayerId,
                RemainingOdd = RemainingOdd.ToArray(),
                RemainingEven = RemainingEven.ToArray(),
                MoveCount = MoveCount
            };
        }

        public override void LoadSerializableState(object state)
        {
            SerializableState s;
            if (state is JsonElement je && je.ValueKind == JsonValueKind.Object)
            {
                s = JsonSerializer.Deserialize<SerializableState>(je.GetRawText())!;
            }
            else if (state is SerializableState ss)
            {
                s = ss;
            }
            else throw new InvalidOperationException("Unsupported board payload.");

            _grid = new int[3,3];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    _grid[r,c] = s.Grid[r][c];

            NextPlayerId = s.NextPlayerId ?? "P1";
            LastPlayerId = s.LastPlayerId;
            RemainingOdd = new HashSet<int>(s.RemainingOdd ?? Array.Empty<int>());
            RemainingEven = new HashSet<int>(s.RemainingEven ?? Array.Empty<int>());
            MoveCount = s.MoveCount;
        }

        public override void Reset()
        {
            _grid = new int[3,3];
            NextPlayerId = "P1";
            LastPlayerId = null;
            RemainingOdd = new(new[] {1,3,5,7,9});
            RemainingEven = new(new[] {2,4,6,8});
            MoveCount = 0;
        }

        public int GetCell(int r, int c) => _grid[r,c];
        public bool IsEmpty(int r, int c) => _grid[r,c] == 0;
        public void Place(int r, int c, int n)
        {
            _grid[r,c] = n;
            MoveCount++;
        }

        public override string Render()
        {
            var sb = new StringBuilder();
            sb.AppendLine("   0  1  2");
            for (int r = 0; r < 3; r++)
            {
                sb.Append(r).Append(' ');
                for (int c = 0; c < 3; c++)
                {
                    var v = _grid[r,c];
                    sb.Append(v == 0 ? " ." : v.ToString().PadLeft(2));
                    sb.Append(' ');
                }
                sb.AppendLine();
            }
            sb.AppendLine($"Next: {NextPlayerId} | Remaining odd: [{string.Join(',', RemainingOdd.OrderBy(x=>x))}] | Remaining even: [{string.Join(',', RemainingEven.OrderBy(x=>x))}]");
            return sb.ToString();
        }

        public sealed class SerializableState
        {
            public int[][] Grid { get; set; } = Array.Empty<int[]>();
            public string? NextPlayerId { get; set; }
            public string? LastPlayerId { get; set; }
            public int[]? RemainingOdd { get; set; }
            public int[]? RemainingEven { get; set; }
            public int MoveCount { get; set; }
        }
    }

    // --- Rules ---
    public class NumTTTRules : IRuleSet<NumTTTBoard, NumTTTMove>
    {
        private readonly Dictionary<string, bool> _isOdd = new(); // playerId -> playsOdd?

        public NumTTTRules(IEnumerable<Player> players, string oddPlayerId)
        {
            foreach (var p in players) _isOdd[p.Id] = (p.Id == oddPlayerId);
        }

        public IEnumerable<NumTTTMove> GetAvailableMoves(NumTTTBoard board, Player player)
        {
            // Enforce turn from board state
            if (player.Id != board.NextPlayerId) yield break;

            var pool = _isOdd[player.Id] ? board.RemainingOdd : board.RemainingEven;
            foreach (var n in pool)
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                        if (board.IsEmpty(r,c))
                            yield return new NumTTTMove(r,c,n, player.Id);
        }

        public bool IsValidMove(NumTTTBoard board, Player player, NumTTTMove move, out string? reason)
        {
            reason = null;
            if (player.Id != board.NextPlayerId) { reason = "Not your turn."; return false; }
            if (move.Row is <0 or >2 || move.Col is <0 or >2) { reason = "Out of bounds."; return false; }
            if (!board.IsEmpty(move.Row, move.Col)) { reason = "Cell occupied."; return false; }
            bool wantsOdd = _isOdd[player.Id];
            if (wantsOdd && (move.Number % 2 == 0)) { reason = "You must place odd numbers."; return false; }
            if (!wantsOdd && (move.Number % 2 != 0)) { reason = "You must place even numbers."; return false; }
            if (move.Number < 1 || move.Number > 9) { reason = "Number must be 1..9."; return false; }
            if (wantsOdd && !board.RemainingOdd.Contains(move.Number)) { reason = "That odd number was already used."; return false; }
            if (!wantsOdd && !board.RemainingEven.Contains(move.Number)) { reason = "That even number was already used."; return false; }
            return true;
        }

        public void ApplyMove(NumTTTBoard board, Player player, NumTTTMove move)
        {
            board.Place(move.Row, move.Col, move.Number);
            if (_isOdd[player.Id]) board.RemainingOdd.Remove(move.Number);
            else board.RemainingEven.Remove(move.Number);

            board.LastPlayerId = player.Id;
            // Flip next player
            board.NextPlayerId = _isOdd[player.Id] ? _isOdd.First(kv=>!kv.Value).Key : _isOdd.First(kv=>kv.Value).Key;
        }

        public bool IsTerminal(NumTTTBoard board, out GameResult result)
        {
            // Check all lines for sum 15 with 3 numbers
            int Sum3(params (int r,int c)[] cells)
            {
                int s=0; foreach (var (r,c) in cells){ var v=board.GetCell(r,c); if(v==0) return -1; s+=v; } return s;
            }
            var lines = new List<(int sum, (int,int)[] cells)>
            {
                (Sum3((0,0),(0,1),(0,2)), new[]{(0,0),(0,1),(0,2)}),
                (Sum3((1,0),(1,1),(1,2)), new[]{(1,0),(1,1),(1,2)}),
                (Sum3((2,0),(2,1),(2,2)), new[]{(2,0),(2,1),(2,2)}),
                (Sum3((0,0),(1,0),(2,0)), new[]{(0,0),(1,0),(2,0)}),
                (Sum3((0,1),(1,1),(2,1)), new[]{(0,1),(1,1),(2,1)}),
                (Sum3((0,2),(1,2),(2,2)), new[]{(0,2),(1,2),(2,2)}),
                (Sum3((0,0),(1,1),(2,2)), new[]{(0,0),(1,1),(2,2)}),
                (Sum3((0,2),(1,1),(2,0)), new[]{(0,2),(1,1),(2,0)}),
            };

            foreach (var (sum, _) in lines)
            {
                if (sum == 15 && board.LastPlayerId is not null)
                {
                    result = new GameResult(true, board.LastPlayerId, $"Winner: {board.LastPlayerId} (sum 15)");
                    return true;
                }
            }

            // Draw: board full or no moves left
            bool anyEmpty=false;
            for (int r=0;r<3;r++) for(int c=0;c<3;c++) if (board.GetCell(r,c)==0) anyEmpty=true;
            var hasOdd = board.RemainingOdd.Count>0;
            var hasEven = board.RemainingEven.Count>0;
            if (!anyEmpty || (!hasOdd && !hasEven))
            {
                result = new GameResult(true, null, "Draw!");
                return true;
            }

            result = new GameResult(false);
            return false;
        }

        public void Rehydrate(NumTTTBoard board)
        {
            // nothing to compute
        }
    }

    // --- Players ---
    public class HumanNumTTTPlayer : Player
    {
        public HumanNumTTTPlayer(string id, string name) : base(id, name, false) {}

        public override async Task<TMove> GetMoveAsync<TBoard, TMove>(TBoard board, IRuleSet<TBoard, TMove> rules, CancellationToken ct)
        {
            if (board is not NumTTTBoard b || rules is not IRuleSet<NumTTTBoard, NumTTTMove> rr)
                throw new InvalidOperationException("Unexpected board/rules for Numerical TicTacToe");

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                Console.Write($"{DisplayName} enter move as 'row col number' (e.g., 0 2 7), or command: ");
                var line = await Task.Run(Console.ReadLine, ct);
                if (line is null) continue;
                line = line.Trim();
                if (CommandRouter.TryHandle(line, b)) continue;

                var parts = line.Split(new[]{' ',',',';','\t'}, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 3 && int.TryParse(parts[0], out var r) && int.TryParse(parts[1], out var c) && int.TryParse(parts[2], out var n))
                {
                    var concrete = new NumTTTMove(r, c, n, Id);
                    // Pre-validate for user feedback
                    if (rr.IsValidMove(b, this, concrete, out var reason))
                        return (TMove)(object)concrete;
                    Console.WriteLine($"Invalid move: {reason}");
                    continue;
                }
                Console.WriteLine("Invalid input. Use 'row col number' or type 'help'.");
            }
        }
    }

    public class ComputerNumTTTPlayer : Player
    {
        private readonly Random _rng = new Random();
        public ComputerNumTTTPlayer(string id, string name) : base(id, name, true){}

        public override Task<TMove> GetMoveAsync<TBoard, TMove>(TBoard board, IRuleSet<TBoard, TMove> rules, CancellationToken ct)
        {
            if (board is not NumTTTBoard b || rules is not IRuleSet<NumTTTBoard, NumTTTMove> rr)
                throw new InvalidOperationException("Unexpected board/rules for Numerical TicTacToe");

            var legal = rr.GetAvailableMoves(b, this).ToList();
            var chosen = legal[_rng.Next(legal.Count)];
            object move = chosen;
            Console.WriteLine($"{DisplayName} plays: r{chosen.Row} c{chosen.Col} = {chosen.Number}");
            return Task.FromResult((TMove)move);
        }
    }

    // --- Minimal command router for help/save/load/undo/redo/board ---
    public static class CommandRouter
    {
        public static Func<bool>? UndoAction { get; set; }
        public static Func<bool>? RedoAction { get; set; }
        public static Action<string>? SaveAction { get; set; }
        public static Action<string>? LoadAction { get; set; }
        public static Action? QuitAction { get; set; }

        public static bool TryHandle(string input, NumTTTBoard board)
        {
            var cmd = input.Trim().ToLowerInvariant();
            if (cmd == "help")
            {
                Console.WriteLine(HelpText());
                return true;
            }
            if (cmd == "board")
            {
                Console.WriteLine(board.Render());
                return true;
            }
            if (cmd == "numbers")
            {
                Console.WriteLine($"Odd remaining: {string.Join(',', board.RemainingOdd.OrderBy(x=>x))}");
                Console.WriteLine($"Even remaining: {string.Join(',', board.RemainingEven.OrderBy(x=>x))}");
                return true;
            }
            if (cmd == "undo") { if (UndoAction?.Invoke() == true) Console.WriteLine("Undid last move."); else Console.WriteLine("Nothing to undo."); return true; }
            if (cmd == "redo") { if (RedoAction?.Invoke() == true) Console.WriteLine("Redid move."); else Console.WriteLine("Nothing to redo."); return true; }
            if (cmd.StartsWith("save ")) { var file = input.Substring(5).Trim(); SaveAction?.Invoke(file); Console.WriteLine($"Saved to {file}"); return true; }
            if (cmd.StartsWith("load ")) { var file = input.Substring(5).Trim(); LoadAction?.Invoke(file); Console.WriteLine($"Loaded from {file} (undo/redo cleared)"); return true; }
            if (cmd == "quit") { QuitAction?.Invoke(); Console.WriteLine("Exiting..."); return true; }
            return false;
        }

        public static string HelpText()
        {
            return """
Numerical Tic-Tac-Toe commands:
  help                 Show this help
  board                Display the current board
  numbers              Show remaining numbers for each side
  row col number       Place a number (e.g., 0 2 7). Player 1 uses odd; Player 2 uses even.
  undo                 Undo the last move
  redo                 Redo the last undone move
  save <file>          Save the current game to a JSON file
  load <file>          Load a game from a JSON file (undo/redo history is cleared)
  quit                 Exit the game
""";
        }
    }

    // --- Program (CLI) ---
    public static class Program
    {
        public static async Task Main()
        {
            Console.WriteLine("=== Numerical Tic-Tac-Toe ===");
            Console.WriteLine("Choose mode: 1) Human vs Human  2) Human vs Computer");
            Console.Write("Enter 1 or 2: ");
            var mode = Console.ReadLine()?.Trim();

            // Decide who is odd (P1) and even (P2)
            var p1Id = "P1";
            var p2Id = "P2";
            Player p1, p2;
            if (mode == "2")
            {
                Console.Write("Do you want to be Odd (1,3,5,7,9)? (y/n): ");
                var ans = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
                if (ans.StartsWith("y"))
                {
                    p1 = new HumanNumTTTPlayer(p1Id, "Human (Odd)");
                    p2 = new ComputerNumTTTPlayer(p2Id, "Computer (Even)");
                }
                else
                {
                    p1 = new ComputerNumTTTPlayer(p1Id, "Computer (Odd)");
                    p2 = new HumanNumTTTPlayer(p2Id, "Human (Even)");
                }
            }
            else
            {
                p1 = new HumanNumTTTPlayer(p1Id, "Player 1 (Odd)");
                p2 = new HumanNumTTTPlayer(p2Id, "Player 2 (Even)");
            }

            var board = new NumTTTBoard();
            var rules = new NumTTTRules(new []{p1,p2}, oddPlayerId: p1Id);
            var help = new HelpDirectory();
            help.Register("help", "Show help text.", "help");
            help.Register("board", "Render the board.", "board");
            help.Register("numbers", "Show remaining numbers.", "numbers");
            help.Register("row col number", "Place a number at row/col.", "0 2 7");
            help.Register("undo/redo", "Undo/redo the last move.", "undo");
            help.Register("save/load", "Save/Load a JSON game file.", "save game.json / load game.json");
            help.Register("quit", "Exit the game.", "quit");

            var controller = new GameController<NumTTTBoard, NumTTTMove>(board, rules, new Player[]{p1,p2}, help);

            var cts = new CancellationTokenSource();

            // Wire command delegates so human players can run global commands from their prompt
            CommandRouter.UndoAction = () => controller.Undo(out var _, out var _);
            CommandRouter.RedoAction = () => controller.Redo(out var _, out var _);
            CommandRouter.SaveAction = (file) => { var storage = new GameStorage<NumTTTBoard, NumTTTMove>(); var json = controller.Save(storage, metadata: new Dictionary<string,string>{{"game","NumericalTicTacToe"}}); System.IO.File.WriteAllText(file, json); };
            CommandRouter.LoadAction = (file) => { if (!System.IO.File.Exists(file)) { Console.WriteLine("File not found."); return; } var json = System.IO.File.ReadAllText(file); var storage = new GameStorage<NumTTTBoard, NumTTTMove>(); controller.Load(storage, json); };
            CommandRouter.QuitAction = () => cts.Cancel();

            try
            {
                var result = await controller.RunAsync(cts.Token);
                Console.WriteLine();
                Console.WriteLine("Final board:");
                Console.WriteLine(controller.RenderBoard());
                Console.WriteLine($"Result: {(result.WinnerPlayerId is null ? "Draw" : "Winner " + result.WinnerPlayerId)}");
            }
            catch (OperationCanceledException) { /* graceful exit */ }

            Console.WriteLine("Game over.");
        }
    }
}