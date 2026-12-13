using System.Globalization;
using System.Numerics;
using CuriousContraptions.Simulation.Rows;

namespace CuriousContraptions.Tests;

/// <summary>A captured L6 view kept as a committed fixture file (testing guidance: fixed test inputs kept as fixture files), read
/// through the solver kernel test interface's view columns. The file lives in <c>CuriousContraptions.tests/Fixtures/row-views</c>; it
/// is whitespace-separated text with invariant round-trip floats, and a line starting with <c>#</c> is a comment:
/// <code>
/// view &lt;SolverPass&gt; &lt;h&gt; &lt;bodies&gt; &lt;rows&gt;
/// body &lt;handle&gt; &lt;1/m&gt; &lt;axis 0 xyz&gt; &lt;axis 1 xyz&gt; &lt;axis 2 xyz&gt; &lt;inverse moments xyz&gt; &lt;v xyz&gt; &lt;ω xyz&gt;
/// row &lt;RowSoftness&gt; &lt;RowBoundKind&gt; &lt;RowPasses bits&gt; &lt;masked 0|1&gt; &lt;target&gt; &lt;C&gt; &lt;k&gt; &lt;c&gt; &lt;RowMeasure&gt;
///     &lt;push cap&gt; &lt;lo&gt; &lt;hi&gt; &lt;coefficient&gt; &lt;Coulomb block&gt; &lt;warm active 0|1&gt; &lt;warm side&gt; &lt;start impulse&gt;
///     &lt;earlier impulse&gt; &lt;normal row count&gt; &lt;normal rows…&gt; &lt;entry count&gt; (&lt;body&gt; &lt;linear xyz&gt; &lt;angular xyz&gt;)…
/// </code>
/// Enum fields are names; an unknown name, an undefined pass bit or a malformed count is refused.</summary>
internal static class RowViewFixtureFile
{
    public static string PathOf(string name) =>
        Path.Combine(twodog.Engine.ResolveProjectDir(), "CuriousContraptions.tests/Fixtures/row-views", name);

    public static (RowView View, SolverPass Pass) Read(string name)
    {
        var tokens = new Queue<string>(File.ReadLines(PathOf(name))
            .Where(line => !line.TrimStart().StartsWith('#'))
            .SelectMany(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        Expect(tokens, "view");
        var pass = Enum<SolverPass>(tokens);
        var view = new RowView { Step = Float(tokens) };
        var bodies = Int(tokens); var rows = Int(tokens);
        view.Begin(bodies, rows);
        for (var b = 0; b < bodies; b++)
        {
            Expect(tokens, "body");
            view.BodyHandle[b] = uint.Parse(tokens.Dequeue(), CultureInfo.InvariantCulture);
            view.InverseMass[b] = Float(tokens);
            for (var k = 0; k < 3; k++) view.PrincipalAxis[3 * b + k] = Vector(tokens);
            view.InversePrincipalMoment[b] = Vector(tokens);
            view.Velocity[b] = Vector(tokens);
            view.Spin[b] = Vector(tokens);
        }
        Span<int> normals = stackalloc int[16];
        for (var i = 0; i < rows; i++)
        {
            Expect(tokens, "row");
            var softness = Enum<RowSoftness>(tokens);
            var bound = Enum<RowBoundKind>(tokens);
            var bits = Int(tokens);
            const int allPasses = (int)(RowPasses.Push | RowPasses.Relax | RowPasses.PostBounce | RowPasses.Kick);
            if ((bits & ~allPasses) != 0) throw new InvalidDataException($"Row {i} names undefined pass bits {bits}.");
            var masked = Flag(tokens);
            var r = view.AddRow(softness, bound, (RowPasses)bits, Float(tokens));
            view.Masked[r] = masked;
            view.Error[r] = Float(tokens); view.Stiffness[r] = Float(tokens); view.Damping[r] = Float(tokens);
            view.Measure[r] = Enum<RowMeasure>(tokens);
            view.PushCap[r] = Float(tokens); view.Lower[r] = Float(tokens); view.Upper[r] = Float(tokens);
            view.Coefficient[r] = Float(tokens); view.CoulombBlock[r] = Int(tokens);
            view.WarmActive[r] = Flag(tokens); view.WarmSide[r] = Side(tokens);
            view.StartImpulse[r] = Float(tokens); view.EarlierImpulse[r] = Float(tokens);
            var normalCount = Int(tokens);
            if (normalCount > normals.Length) throw new InvalidDataException($"Row {i} names {normalCount} normal rows.");
            for (var n = 0; n < normalCount; n++) normals[n] = Int(tokens);
            // A fixture's Coulomb rows name contact normal rows only, each counted whole.
            if (normalCount > 0) view.SetNormalRows(r, normals[..normalCount], Enumerable.Repeat(1f, normalCount).ToArray());
            var entries = Int(tokens);
            for (var e = 0; e < entries; e++)
            {
                var body = Int(tokens);
                if (body < 0 || body >= bodies) throw new InvalidDataException($"Row {i} names body {body} of {bodies}.");
                view.AddEntry(body, Vector(tokens), Vector(tokens));
            }
        }
        if (tokens.Count != 0) throw new InvalidDataException($"{tokens.Count} tokens follow the last row.");
        return (view, pass);
    }

    private static void Expect(Queue<string> tokens, string word)
    {
        var token = tokens.Dequeue();
        if (token != word) throw new InvalidDataException($"Expected '{word}', read '{token}'.");
    }

    private static float Float(Queue<string> tokens) => float.Parse(tokens.Dequeue(), NumberStyles.Float, CultureInfo.InvariantCulture);
    private static int Int(Queue<string> tokens) => int.Parse(tokens.Dequeue(), NumberStyles.Integer, CultureInfo.InvariantCulture);
    private static Vector3 Vector(Queue<string> tokens) => new(Float(tokens), Float(tokens), Float(tokens));

    /// <summary>A box row's warm side as the fixture writes it, its sign: −1, 0 or 1.</summary>
    private static BoxSide Side(Queue<string> tokens)
    {
        var token = tokens.Dequeue();
        return sbyte.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var sign) && System.Enum.IsDefined((BoxSide)sign)
            ? (BoxSide)sign
            : throw new InvalidDataException($"Expected a box side −1, 0 or 1, read '{token}'.");
    }

    private static bool Flag(Queue<string> tokens) => tokens.Dequeue() switch
    {
        "0" => false,
        "1" => true,
        var other => throw new InvalidDataException($"Expected 0 or 1, read '{other}'."),
    };

    private static T Enum<T>(Queue<string> tokens) where T : struct, System.Enum
    {
        var token = tokens.Dequeue();
        return System.Enum.TryParse<T>(token, ignoreCase: false, out var value) && System.Enum.IsDefined(value) && !int.TryParse(token, out _)
            ? value
            : throw new InvalidDataException($"'{token}' is not a {typeof(T).Name}.");
    }
}
