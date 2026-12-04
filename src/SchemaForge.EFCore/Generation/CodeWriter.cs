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
            _builder.Append('\n');
            return;
        }

        // Always emit '\n' (never Environment.NewLine) so generated output is
        // byte-identical regardless of the host OS.
        _builder.Append(' ', _indent * 4).Append(text).Append('\n');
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
