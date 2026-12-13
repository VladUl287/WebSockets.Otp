using System.Text;
using System.Runtime.CompilerServices;

namespace WebSockets.Otp.Core.Utils;

public static class CSharpTrieCodeGenerator
{
    private sealed record Value(byte[] Bytes, int Index);

    public static string GenerateTrie(byte[][] values)
    {
        var mapped = values
            .Select((b, i) => new Value(b, i))
            .ToList();

        var body = new StringBuilder();
        body.Append(Build(mapped, 0));
        body.Append("return -1;");

        var sb = new StringBuilder();
        sb.Append("using System;using System.Runtime.InteropServices;using System.Runtime.CompilerServices;");
        sb.Append("using System;public static class GeneratedTrie{public static int Resolve(System.ReadOnlyMemory<byte> b){var a=b.Span;");
        sb.Append($"ref var refer = ref MemoryMarshal.GetReference(a);");
        sb.Append(body);
        sb.Append("}}");
        return sb.ToString();
    }

    private static string Build(List<Value> values, int depth)
    {
        values.Sort((x, y) => y.Bytes.Length.CompareTo(x.Bytes.Length));

        var d = depth;
        var count = values.Count;

        if (count == 0) return "return -1;";
        if (count == 1 && d == values[0].Bytes.Length)
            return $"return (a.Length == {values[0].Bytes.Length}) ? {values[0].Index} : -1;";

        if (count == 1)
        {
            var v = values[0];
            var b = v.Bytes;
            var chunks = new List<string>();

            var i = d;
            while (i < b.Length - 8)
            {
                byte a1 = b[i], a2 = b[i + 1], a3 = b[i + 2], a4 = b[i + 3];

                var packValue = Unsafe.As<byte, long>(ref b[i]);
                chunks.Add($"(Unsafe.As<byte, long>(ref Unsafe.Add(ref refer, {i})) == {packValue}l)");
                i += 4;
            }

            while (i < b.Length - 4)
            {
                byte a1 = b[i], a2 = b[i + 1], a3 = b[i + 2], a4 = b[i + 3];

                int packValue = unchecked(a1 | (a2 << 8) | (a3 << 16) | (a4 << 24));
                chunks.Add($"(Unsafe.As<byte, int>(ref Unsafe.Add(ref refer, {i})) == {packValue})");
                i += 4;
            }

            while (i < b.Length)
            {
                chunks.Add($"a[{i}] == {b[i]}");
                i++;
            }

            return $"return (a.Length == {b.Length} && {string.Join(" && ", chunks)}) ? {v.Index} : -1;";
        }

        bool canPack8 = values.All(c => (c.Bytes.Length - d) > 8);
        bool canPack4 = values.All(c => (c.Bytes.Length - d) > 4);
        bool canPack3 = values.All(c => (c.Bytes.Length - d) > 3);

        var map = new Dictionary<long, List<Value>>();

        if (canPack8)
        {
            foreach (var value in values)
            {
                var b = value.Bytes;

                if (d + 7 < b.Length)
                {
                    var packed = Unsafe.As<byte, long>(ref value.Bytes[d]);
                    if (!map.TryGetValue(packed, out var list))
                    {
                        list = [];
                        map[packed] = list;
                    }
                    list.Add(value);
                    continue;
                }

                if (d < b.Length)
                {
                    int by = b[d];
                    if (!map.TryGetValue(by, out var list))
                    {
                        list = [];
                        map[by] = list;
                    }
                    list.Add(value);
                }
            }

            var sb = new StringBuilder();
            sb.Append($"if (a.Length < {d + 8}) return -1;");
            sb.Append($"switch (Unsafe.As<byte, long>(ref Unsafe.Add(ref refer, {d}))) {{");
            foreach (var kv in map)
            {
                sb.Append($"case {kv.Key}l: {{");
                sb.Append(Build(kv.Value, d + 8));
                sb.Append('}');
            }
            sb.Append("default: return -1;}");
            return sb.ToString();
        }
        if (canPack4)
        {
            foreach (var value in values)
            {
                var b = value.Bytes;

                if (d + 3 < b.Length)
                {
                    int packed = unchecked(b[d] | (b[d + 1] << 8) | (b[d + 2] << 16) | (b[d + 3] << 24));
                    if (!map.TryGetValue(packed, out var list))
                    {
                        list = [];
                        map[packed] = list;
                    }
                    list.Add(value);
                    continue;
                }

                if (d < b.Length)
                {
                    int by = b[d];
                    if (!map.TryGetValue(by, out var list))
                    {
                        list = [];
                        map[by] = list;
                    }
                    list.Add(value);
                }
            }

            var sb = new StringBuilder();
            sb.Append($"if (a.Length < {d + 4}) return -1;");
            sb.Append($"switch (Unsafe.As<byte, int>(ref Unsafe.Add(ref refer, {d}))) {{");
            foreach (var kv in map)
            {
                sb.Append($"case {kv.Key}: {{");
                sb.Append(Build(kv.Value, d + 4));
                sb.Append('}');
            }
            sb.Append("default: return -1;}");
            return sb.ToString();
        }
        else if (canPack3)
        {
            foreach (var value in values)
            {
                var b = value.Bytes;

                if (d + 2 < b.Length)
                {
                    int packed = unchecked(b[d] | (b[d + 1] << 8) | (b[d + 2] << 16));
                    if (!map.TryGetValue(packed, out var list))
                    {
                        list = [];
                        map[packed] = list;
                    }
                    list.Add(value);
                    continue;
                }

                if (d < b.Length)
                {
                    int by = b[d];
                    if (!map.TryGetValue(by, out var list))
                    {
                        list = [];
                        map[by] = list;
                    }
                    list.Add(value);
                }
            }

            var sb = new StringBuilder();
            sb.Append($"if (a.Length < {d + 3}) return -1;");
            sb.Append($"switch (a[{d}] | (a[{d + 1}] << 8) | (a[{d + 2}] << 16)) {{");
            foreach (var kv in map)
            {
                sb.Append($"case {kv.Key}: {{");
                sb.Append(Build(kv.Value, d + 3));
                sb.Append('}');
            }
            sb.Append("default: return -1;}");
            return sb.ToString();
        }
        else
        {
            int defaultIndex = -1;

            foreach (var value in values)
            {
                var b = value.Bytes;

                if (d < b.Length)
                {
                    int by = b[d];
                    if (!map.TryGetValue(by, out var list))
                    {
                        list = [];
                        map[by] = list;
                    }
                    list.Add(value);
                    continue;
                }

                defaultIndex = value.Index;
            }

            var sb = new StringBuilder();
            sb.Append($"if (a.Length < {d + 1}) return {defaultIndex};");
            sb.Append($"switch (a[{d}]) {{");
            foreach (var kv in map)
            {
                sb.Append($"case {kv.Key}: {{");
                sb.Append(Build(kv.Value, d + 1));
                sb.Append('}');
            }
            sb.Append($"default: return -1;}}");
            return sb.ToString();
        }
    }
}
