namespace BackgroundEraserPro.Core.MaskProcessing;

public interface IHistoryEntry
{
    string Description { get; }
    long EstimatedBytes { get; }
    void Undo();
    void Redo();
}

public sealed class MaskDeltaHistoryEntry : IHistoryEntry
{
    private readonly AlphaMask _targetMask;
    private readonly MaskDelta _delta;

    public MaskDeltaHistoryEntry(AlphaMask targetMask, MaskDelta delta)
    {
        _targetMask = targetMask;
        _delta = delta;
    }

    public string Description => _delta.Description;
    public long EstimatedBytes => _delta.EstimatedBytes;

    public void Undo() => _targetMask.ApplyRegion(_delta.X, _delta.Y, _delta.Width, _delta.Height, _delta.BeforeRle);
    public void Redo() => _targetMask.ApplyRegion(_delta.X, _delta.Y, _delta.Width, _delta.Height, _delta.AfterRle);
}

public sealed class DelegateHistoryEntry : IHistoryEntry
{
    private readonly Action _undo;
    private readonly Action _redo;

    public DelegateHistoryEntry(string description, long estimatedBytes, Action undo, Action redo)
    {
        Description = description;
        EstimatedBytes = Math.Max(64, estimatedBytes);
        _undo = undo;
        _redo = redo;
    }

    public string Description { get; }
    public long EstimatedBytes { get; }
    public void Undo() => _undo();
    public void Redo() => _redo();
}

/// <summary>
/// Memory-aware Undo/Redo stack enforcing both step-count and byte-budget limits.
/// Oldest entries are evicted automatically when either cap is exceeded.
/// </summary>
public sealed class UndoRedoHistory
{
    private readonly LinkedList<IHistoryEntry> _undoStack = new();
    private readonly Stack<IHistoryEntry> _redoStack = new();
    private long _totalBytes;

    public int MaxSteps { get; set; }
    public long MaxBytes { get; set; }

    public int UndoCount => _undoStack.Count;
    public int RedoCount => _redoStack.Count;
    public long TotalEstimatedBytes => _totalBytes;
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public string? NextUndoDescription => _undoStack.Last?.Value.Description;
    public string? NextRedoDescription => _redoStack.Count > 0 ? _redoStack.Peek().Description : null;

    public event EventHandler? Changed;

    public UndoRedoHistory(int maxSteps = 30, long maxBytes = 256L * 1024 * 1024)
    {
        MaxSteps = Math.Max(1, maxSteps);
        MaxBytes = Math.Max(1024, maxBytes);
    }

    public void Record(IHistoryEntry entry)
    {
        // Clear redo stack on new branch
        while (_redoStack.Count > 0)
        {
            _totalBytes -= _redoStack.Pop().EstimatedBytes;
        }

        _undoStack.AddLast(entry);
        _totalBytes += entry.EstimatedBytes;

        EnforceLimits();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool Undo()
    {
        if (_undoStack.Last is null) return false;
        var entry = _undoStack.Last.Value;
        _undoStack.RemoveLast();
        entry.Undo();
        _redoStack.Push(entry);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (_redoStack.Count == 0) return false;
        var entry = _redoStack.Pop();
        entry.Redo();
        _undoStack.AddLast(entry);
        EnforceLimits();
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _totalBytes = 0;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateLimits(int maxSteps, long maxBytes)
    {
        MaxSteps = Math.Max(1, maxSteps);
        MaxBytes = Math.Max(1024, maxBytes);
        EnforceLimits();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void EnforceLimits()
    {
        while (_undoStack.Count > MaxSteps || (_totalBytes > MaxBytes && _undoStack.Count > 1))
        {
            if (_undoStack.First is null) break;
            _totalBytes -= _undoStack.First.Value.EstimatedBytes;
            _undoStack.RemoveFirst();
        }
        if (_totalBytes < 0) _totalBytes = 0;
    }
}
