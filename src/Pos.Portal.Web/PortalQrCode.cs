using System.Text;

namespace Pos.Portal.Web;

/// <summary>
/// Minimal self-contained QR Code generator (Byte mode, ECC Level L, Versions 1–8) rendering crisp inline SVG.
/// Avoids third-party NuGet dependencies so Pos.Portal.Web remains dependency-light.
/// </summary>
public static class PortalQrCode
{
    private readonly record struct VersionSpec(
        int Version,
        int DataCodewords,
        int EcPerBlock,
        int BlockCount,
        int[] AlignmentCenters,
        int RemainderBits);

    // ISO/IEC 18004 ECC Level L specifications for Versions 1 through 8 (supports up to 192 UTF-8 bytes).
    private static readonly VersionSpec[] Specs =
    [
        new(1, 19, 7, 1, [], 0),
        new(2, 34, 10, 1, [6, 18], 7),
        new(3, 55, 15, 1, [6, 22], 7),
        new(4, 80, 20, 1, [6, 26], 7),
        new(5, 108, 26, 1, [6, 30], 7),
        new(6, 136, 18, 2, [6, 34], 7),
        new(7, 156, 20, 2, [6, 22, 38], 0),
        new(8, 194, 24, 2, [6, 24, 42], 0),
    ];

    public static string RenderSvg(string text, string accessibleLabel, int quietZone = 3)
    {
        var matrix = Encode(text);
        var size = matrix.GetLength(0);
        var total = size + quietZone * 2;
        var path = new StringBuilder();

        for (var y = 0; y < size; y++)
        {
            var runStart = -1;
            for (var x = 0; x <= size; x++)
            {
                var dark = x < size && matrix[y, x];
                if (dark && runStart < 0)
                {
                    runStart = x;
                }
                else if (!dark && runStart >= 0)
                {
                    var len = x - runStart;
                    path.Append('M').Append(runStart + quietZone).Append(',').Append(y + quietZone)
                        .Append('h').Append(len).Append("v1h-").Append(len).Append('z');
                    runStart = -1;
                }
            }
        }

        return $"<svg class=\"portal-qr\" xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {total} {total}\" role=\"img\" aria-label=\"{PortalHtml.Escape(accessibleLabel)}\" shape-rendering=\"crispEdges\">"
             + $"<rect width=\"{total}\" height=\"{total}\" fill=\"#ffffff\"/>"
             + $"<path d=\"{path}\" fill=\"#1b1a17\"/></svg>";
    }

    public static bool[,] Encode(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        var utf8 = Encoding.UTF8.GetBytes(text);
        var spec = Specs.FirstOrDefault(candidate => utf8.Length <= candidate.DataCodewords - 2);
        if (spec.Version == 0)
        {
            throw new ArgumentException($"QR payload too long ({utf8.Length} bytes; max {Specs[^1].DataCodewords - 2}).", nameof(text));
        }

        var bits = new List<bool>(spec.DataCodewords * 8);
        AppendBits(bits, 0b0100, 4); // Byte mode
        AppendBits(bits, utf8.Length, 8); // Char count (8 bits for versions 1-9)
        foreach (var b in utf8)
        {
            AppendBits(bits, b, 8);
        }

        var capacityBits = spec.DataCodewords * 8;
        var terminator = Math.Min(4, capacityBits - bits.Count);
        AppendBits(bits, 0, terminator);
        while (bits.Count % 8 != 0)
        {
            bits.Add(false);
        }

        var padIndex = 0;
        while (bits.Count < capacityBits)
        {
            AppendBits(bits, padIndex++ % 2 == 0 ? 0xEC : 0x11, 8);
        }

        var dataBytes = new byte[spec.DataCodewords];
        for (var i = 0; i < dataBytes.Length; i++)
        {
            byte value = 0;
            for (var b = 0; b < 8; b++)
            {
                if (bits[i * 8 + b]) value |= (byte)(1 << (7 - b));
            }
            dataBytes[i] = value;
        }

        var blockDataLen = spec.DataCodewords / spec.BlockCount;
        var dataBlocks = new byte[spec.BlockCount][];
        var ecBlocks = new byte[spec.BlockCount][];
        var generator = ReedSolomonGenerator(spec.EcPerBlock);
        for (var blk = 0; blk < spec.BlockCount; blk++)
        {
            dataBlocks[blk] = dataBytes.AsSpan(blk * blockDataLen, blockDataLen).ToArray();
            ecBlocks[blk] = ComputeReedSolomon(dataBlocks[blk], generator);
        }

        var finalBits = new List<bool>((spec.DataCodewords + spec.BlockCount * spec.EcPerBlock) * 8 + spec.RemainderBits);
        for (var i = 0; i < blockDataLen; i++)
        {
            for (var blk = 0; blk < spec.BlockCount; blk++)
            {
                AppendBits(finalBits, dataBlocks[blk][i], 8);
            }
        }
        for (var i = 0; i < spec.EcPerBlock; i++)
        {
            for (var blk = 0; blk < spec.BlockCount; blk++)
            {
                AppendBits(finalBits, ecBlocks[blk][i], 8);
            }
        }
        AppendBits(finalBits, 0, spec.RemainderBits);

        var size = spec.Version * 4 + 17;
        var modules = new bool[size, size];
        var isFunction = new bool[size, size];
        DrawFunctionPatterns(modules, isFunction, spec);
        DrawCodewords(modules, isFunction, finalBits);

        var bestMask = 0;
        var bestPenalty = int.MaxValue;
        for (var mask = 0; mask < 8; mask++)
        {
            var candidate = (bool[,])modules.Clone();
            ApplyMask(candidate, isFunction, mask);
            DrawFormatBits(candidate, mask);
            var penalty = EvaluatePenalty(candidate);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                bestMask = mask;
            }
        }

        ApplyMask(modules, isFunction, bestMask);
        DrawFormatBits(modules, bestMask);
        return modules;
    }

    private static void DrawFunctionPatterns(bool[,] modules, bool[,] isFunction, VersionSpec spec)
    {
        var size = modules.GetLength(0);

        for (var i = 0; i < size; i++)
        {
            SetFunction(modules, isFunction, 6, i, i % 2 == 0);
            SetFunction(modules, isFunction, i, 6, i % 2 == 0);
        }

        DrawFinderPattern(modules, isFunction, 3, 3);
        DrawFinderPattern(modules, isFunction, size - 4, 3);
        DrawFinderPattern(modules, isFunction, 3, size - 4);

        var centers = spec.AlignmentCenters;
        for (var i = 0; i < centers.Length; i++)
        {
            for (var j = 0; j < centers.Length; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == centers.Length - 1) || (i == centers.Length - 1 && j == 0))
                {
                    continue;
                }
                DrawAlignmentPattern(modules, isFunction, centers[i], centers[j]);
            }
        }

        // Reserve format info strips
        for (var i = 0; i <= 8; i++)
        {
            if (i != 6)
            {
                SetFunction(modules, isFunction, 8, i, false);
                SetFunction(modules, isFunction, i, 8, false);
            }
        }
        for (var i = size - 8; i < size; i++)
        {
            SetFunction(modules, isFunction, 8, i, false);
            SetFunction(modules, isFunction, i, 8, false);
        }
        SetFunction(modules, isFunction, 8, size - 8, true); // Dark module

        if (spec.Version >= 7)
        {
            var rem = spec.Version;
            for (var i = 0; i < 12; i++)
            {
                rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            }
            var bits = (spec.Version << 12) | rem;
            for (var i = 0; i < 18; i++)
            {
                var bit = ((bits >> i) & 1) != 0;
                var a = size - 11 + (i % 3);
                var b = i / 3;
                SetFunction(modules, isFunction, a, b, bit);
                SetFunction(modules, isFunction, b, a, bit);
            }
        }
    }

    private static void DrawFinderPattern(bool[,] modules, bool[,] isFunction, int cx, int cy)
    {
        var size = modules.GetLength(0);
        for (var dy = -4; dy <= 4; dy++)
        {
            for (var dx = -4; dx <= 4; dx++)
            {
                var x = cx + dx;
                var y = cy + dy;
                if (x < 0 || x >= size || y < 0 || y >= size) continue;
                var dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                SetFunction(modules, isFunction, x, y, dist != 2 && dist != 4);
            }
        }
    }

    private static void DrawAlignmentPattern(bool[,] modules, bool[,] isFunction, int cx, int cy)
    {
        for (var dy = -2; dy <= 2; dy++)
        {
            for (var dx = -2; dx <= 2; dx++)
            {
                var dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                SetFunction(modules, isFunction, cx + dx, cy + dy, dist != 1);
            }
        }
    }

    private static void DrawCodewords(bool[,] modules, bool[,] isFunction, List<bool> bits)
    {
        var size = modules.GetLength(0);
        var bitIndex = 0;
        for (var right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (var vert = 0; vert < size; vert++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    var upward = ((right + 1) & 2) == 0;
                    var y = upward ? size - 1 - vert : vert;
                    if (!isFunction[y, x] && bitIndex < bits.Count)
                    {
                        modules[y, x] = bits[bitIndex++];
                    }
                }
            }
        }
    }

    private static void ApplyMask(bool[,] modules, bool[,] isFunction, int mask)
    {
        var size = modules.GetLength(0);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (isFunction[y, x]) continue;
                var invert = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (x / 3 + y / 2) % 2 == 0,
                    5 => (x * y) % 2 + (x * y) % 3 == 0,
                    6 => ((x * y) % 2 + (x * y) % 3) % 2 == 0,
                    7 => ((x + y) % 2 + (x * y) % 3) % 2 == 0,
                    _ => false
                };
                if (invert) modules[y, x] = !modules[y, x];
            }
        }
    }

    private static void DrawFormatBits(bool[,] modules, int mask)
    {
        var size = modules.GetLength(0);
        var data = (0b01 << 3) | mask; // ECC Level L = 01
        var rem = data;
        for (var i = 0; i < 10; i++)
        {
            rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        }
        var bits = ((data << 10) | rem) ^ 0x5412;

        for (var i = 0; i <= 5; i++) modules[i, 8] = Bit(bits, i);
        modules[7, 8] = Bit(bits, 6);
        modules[8, 8] = Bit(bits, 7);
        modules[8, 7] = Bit(bits, 8);
        for (var i = 9; i < 15; i++) modules[8, 14 - i] = Bit(bits, i);

        for (var i = 0; i < 8; i++) modules[8, size - 1 - i] = Bit(bits, i);
        for (var i = 8; i < 15; i++) modules[size - 15 + i, 8] = Bit(bits, i);
        modules[size - 8, 8] = true;
    }

    private static int EvaluatePenalty(bool[,] modules)
    {
        var size = modules.GetLength(0);
        var penalty = 0;
        var darkCount = 0;

        for (var y = 0; y < size; y++)
        {
            var runColor = modules[y, 0];
            var runLen = 0;
            for (var x = 0; x < size; x++)
            {
                if (modules[y, x]) darkCount++;
                if (modules[y, x] == runColor)
                {
                    runLen++;
                    if (runLen == 5) penalty += 3;
                    else if (runLen > 5) penalty++;
                }
                else
                {
                    runColor = modules[y, x];
                    runLen = 1;
                }
            }
        }

        for (var x = 0; x < size; x++)
        {
            var runColor = modules[0, x];
            var runLen = 0;
            for (var y = 0; y < size; y++)
            {
                if (modules[y, x] == runColor)
                {
                    runLen++;
                    if (runLen == 5) penalty += 3;
                    else if (runLen > 5) penalty++;
                }
                else
                {
                    runColor = modules[y, x];
                    runLen = 1;
                }
            }
        }

        for (var y = 0; y < size - 1; y++)
        {
            for (var x = 0; x < size - 1; x++)
            {
                var c = modules[y, x];
                if (c == modules[y, x + 1] && c == modules[y + 1, x] && c == modules[y + 1, x + 1])
                {
                    penalty += 3;
                }
            }
        }

        var total = size * size;
        var k = Math.Abs(darkCount * 20 - total * 10) / total;
        penalty += k * 10;
        return penalty;
    }

    private static byte[] ReedSolomonGenerator(int degree)
    {
        var result = new byte[degree];
        result[^1] = 1;
        byte root = 1;
        for (var i = 0; i < degree; i++)
        {
            for (var j = 0; j < degree; j++)
            {
                result[j] = MultiplyGf(result[j], root);
                if (j + 1 < degree) result[j] ^= result[j + 1];
            }
            root = MultiplyGf(root, 0x02);
        }
        return result;
    }

    private static byte[] ComputeReedSolomon(byte[] data, byte[] generator)
    {
        var result = new byte[generator.Length];
        foreach (var b in data)
        {
            var factor = (byte)(b ^ result[0]);
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (var i = 0; i < generator.Length; i++)
            {
                result[i] ^= MultiplyGf(generator[i], factor);
            }
        }
        return result;
    }

    private static byte MultiplyGf(byte x, byte y)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    private static void SetFunction(bool[,] modules, bool[,] isFunction, int x, int y, bool dark)
    {
        modules[y, x] = dark;
        isFunction[y, x] = true;
    }

    private static void AppendBits(List<bool> bits, int value, int count)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            bits.Add(((value >> i) & 1) != 0);
        }
    }

    private static bool Bit(int value, int index) => ((value >> index) & 1) != 0;
}
