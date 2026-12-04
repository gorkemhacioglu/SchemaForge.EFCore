using System.Text;

namespace SchemaForge.EFCore.Generation;

/// <summary>A tiny indented writer for emitting C# source text.</summary>
internal sealed class CodeWriter
{
    private readonly StringBuilder _builder = new();
    private int _indent;

    public void Line(string text = "")
    {
        if (text.Length == 0)
        {
            _builder.AppendLine();
            return;
        }

        _builder.Append(' ', _indent * 4).AppendLine(text);
    }

    public void Open(string header)
    {
        Line(header);
        Line("{");
        _indent++;
    }

    public void Close()
    {
        _indent--;
        Line("}");
    }

    public override string ToString() => _builder.ToString();
}
