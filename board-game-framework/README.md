# Board Game Framework

A generic, extensible C# framework for building turn-based board games with console UI support.

## Features

- **Generic Architecture** - Type-safe interfaces for any board game implementation
- **Undo/Redo System** - Full history with board state snapshots
- **Save/Load** - JSON serialisation for game persistence
- **Turn Management** - Automatic player rotation with circular enumeration
- **Validation** - Move validation with detailed error messages
- **Help System** - Built-in command documentation

## Core Components

### Interfaces

```csharp
IMove              // Represents a game move with description and player ID
IRuleSet<TBoard, TMove>  // Defines game rules, validation, and terminal conditions
IGameSnapshot      // For serialising game state
```

### Classes

```csharp
GameBoard<TMove>           // Abstract base for board state
Player                     // Abstract base for human/computer players
GameController<TBoard, TMove>  // Main game orchestrator
GameHistory<TBoard, TMove>     // Undo/redo stack
GameStorage<TBoard, TMove>     // JSON save/load
HelpDirectory              // Command documentation
```

## Sample Game: Numerical Tic-Tac-Toe

A variant of Tic-Tac-Toe where:
- Player 1 uses odd numbers (1, 3, 5, 7, 9)
- Player 2 uses even numbers (2, 4, 6, 8)
- Goal: Make any row, column, or diagonal sum to **15**
- Each number can only be used once

### Game Modes
- Human vs Human
- Human vs Computer (random AI)

### Commands
| Command | Description |
|---------|-------------|
| `row col number` | Place a number (e.g., `0 2 7`) |
| `help` | Show available commands |
| `board` | Display current board state |
| `numbers` | Show remaining numbers |
| `undo` | Undo last move |
| `redo` | Redo undone move |
| `save <file>` | Save game to JSON file |
| `load <file>` | Load game from JSON file |
| `quit` | Exit the game |

## Project Structure

```
board-game-framework/
├── BoardGameFramework/
│   ├── BoardGameFramework.cs    # Core framework
│   └── BoardGameFramework.csproj
├── SampleGames/
│   └── NumericalTicTacToe/
│       ├── NumericalTicTacToe.cs  # Game implementation
│       └── NumericalTicTacToe.csproj
├── BoardGameFramework.sln
└── README.md
```

## Requirements

- .NET 8.0 SDK

## Building & Running

```bash
# Build the solution
dotnet build BoardGameFramework.sln

# Run Numerical Tic-Tac-Toe
cd SampleGames/NumericalTicTacToe
dotnet run
```

## Example Gameplay

```
=== Numerical Tic-Tac-Toe ===
Choose mode: 1) Human vs Human  2) Human vs Computer
Enter 1 or 2: 1

   0  1  2
0  .  .  .
1  .  .  .
2  .  .  .
Next: P1 | Remaining odd: [1,3,5,7,9] | Remaining even: [2,4,6,8]

Player 1 (Odd) enter move as 'row col number' (e.g., 0 2 7), or command: 1 1 5

   0  1  2
0  .  .  .
1  .  5  .
2  .  .  .
Next: P2 | Remaining odd: [1,3,7,9] | Remaining even: [2,4,6,8]
```

## Extending the Framework

To create a new game:

1. **Define your Move** - Implement `IMove`
2. **Create your Board** - Extend `GameBoard<TMove>`
3. **Implement Rules** - Implement `IRuleSet<TBoard, TMove>`
4. **Create Players** - Extend `Player` for human/AI

```csharp
public record MyMove(int Position, string PlayerId) : IMove
{
    public string Description => $"Place at {Position}";
}

public class MyBoard : GameBoard<MyMove>
{
    public override object GetSerializableState() { /* ... */ }
    public override void LoadSerializableState(object state) { /* ... */ }
    public override void Reset() { /* ... */ }
    public override string Render() { /* ... */ }
}
```

## Author

Alexander Coombes

## License

MIT License
