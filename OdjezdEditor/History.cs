namespace OdjezdEditor;

public class History
{
    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Push(string state)
    {
        _undo.Push(state);
        _redo.Clear();
    }

    public string Undo(string current)
    {
        _redo.Push(current);
        return _undo.Pop();
    }

    public string Redo(string current)
    {
        _undo.Push(current);
        return _redo.Pop();
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}