using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinArcher.DocGen;

public readonly record struct GifFrame(byte[] BgraPixels, int DelayCs);

public sealed record GifEncodeResult(
    byte[] PaletteRgb,
    List<byte[]> CompositedIndexedFrames,
    int EmittedFrameCount);

/// <summary>
/// Dependency-free animated GIF89a encoder with an adaptive 255-color Median-Cut
/// palette (index 255 reserved for delta-frame transparency), dirty-rectangle
/// frame cropping, NETSCAPE2.0 infinite looping, and LZW compression.
/// </summary>
public static class GifEncoder
{
    private const int MaxOpaqueColors = 255;
    private const int TransparentIndex = 255;
    private const int HistSize = 32 * 32 * 32; // RGB555

    private struct HistBin
    {
        public int R5;
        public int G5;
        public int B5;
        public long Count;
        public double SumR;
        public double SumG;
        public double SumB;
    }

    private sealed class ColorBox
    {
        public required List<HistBin> Bins { get; init; }
        public double Weight { get; private set; }
        public int RangeR { get; private set; }
        public int RangeG { get; private set; }
        public int RangeB { get; private set; }

        public int MaxRange => Math.Max(RangeR, Math.Max(RangeG, RangeB));

        public void ComputeStats()
        {
            int minR = 255, maxR = 0;
            int minG = 255, maxG = 0;
            int minB = 255, maxB = 0;
            double totalWeight = 0.0;

            for (int i = 0; i < Bins.Count; i++)
            {
                var bin = Bins[i];
                double inv = 1.0 / bin.Count;
                int r = (int)Math.Round(bin.SumR * inv);
                int g = (int)Math.Round(bin.SumG * inv);
                int b = (int)Math.Round(bin.SumB * inv);

                if (r < minR) minR = r;
                if (r > maxR) maxR = r;
                if (g < minG) minG = g;
                if (g > maxG) maxG = g;
                if (b < minB) minB = b;
                if (b > maxB) maxB = b;

                totalWeight += Math.Sqrt(bin.Count);
            }

            RangeR = maxR - minR;
            RangeG = maxG - minG;
            RangeB = maxB - minB;
            Weight = totalWeight;
        }
    }

    public static GifEncodeResult SaveAnimatedGif(
        string outputPath,
        int width,
        int height,
        IReadOnlyList<GifFrame> frames)
    {
        if (frames.Count == 0)
        {
            throw new ArgumentException("At least one frame is required.", nameof(frames));
        }

        // 1. Build RGB555 histogram across all frames.
        var histogram = new HistBin[HistSize];
        for (int f = 0; f < frames.Count; f++)
        {
            byte[] pixels = frames[f].BgraPixels;
            int pixelCount = width * height;
            for (int p = 0; p < pixelCount; p++)
            {
                int o = p * 4;
                byte b = pixels[o];
                byte g = pixels[o + 1];
                byte r = pixels[o + 2];

                int idx = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
                ref var bin = ref histogram[idx];
                if (bin.Count == 0)
                {
                    bin.R5 = r >> 3;
                    bin.G5 = g >> 3;
                    bin.B5 = b >> 3;
                }
                bin.Count++;
                bin.SumR += r;
                bin.SumG += g;
                bin.SumB += b;
            }
        }

        var nonEmptyBins = new List<HistBin>(4096);
        for (int i = 0; i < HistSize; i++)
        {
            if (histogram[i].Count > 0)
            {
                nonEmptyBins.Add(histogram[i]);
            }
        }

        // 2. Build 255-color Median-Cut palette (sqrt-count weighted so small accents stay vivid).
        byte[] paletteRgb = BuildMedianCutPalette(nonEmptyBins);

        // 3. Build O(1) RGB555 lookup table mapping any RGB555 color to nearest palette index (0..254).
        byte[] lut = BuildColorLookupTable(paletteRgb);

        // 4. Quantize all frames to palette indices.
        int totalPixels = width * height;
        var quantizedFrames = new List<byte[]>(frames.Count);
        for (int f = 0; f < frames.Count; f++)
        {
            byte[] pixels = frames[f].BgraPixels;
            byte[] indexed = new byte[totalPixels];
            for (int p = 0; p < totalPixels; p++)
            {
                int o = p * 4;
                int lutIdx = ((pixels[o + 2] >> 3) << 10) | ((pixels[o + 1] >> 3) << 5) | (pixels[o] >> 3);
                indexed[p] = lut[lutIdx];
            }
            quantizedFrames.Add(indexed);
        }

        // 5. Collapse identical consecutive frames by accumulating delay.
        var emittedIndices = new List<int>(frames.Count);
        var emittedDelays = new List<int>(frames.Count);
        emittedIndices.Add(0);
        emittedDelays.Add(Math.Max(2, frames[0].DelayCs));

        for (int f = 1; f < quantizedFrames.Count; f++)
        {
            byte[] prev = quantizedFrames[emittedIndices[^1]];
            byte[] curr = quantizedFrames[f];
            bool identical = prev.AsSpan().SequenceEqual(curr);
            if (identical)
            {
                emittedDelays[^1] += Math.Max(2, frames[f].DelayCs);
            }
            else
            {
                emittedIndices.Add(f);
                emittedDelays.Add(Math.Max(2, frames[f].DelayCs));
            }
        }

        // 6. Write GIF89a stream.
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(fs, Encoding.ASCII);

        // Header
        writer.Write(Encoding.ASCII.GetBytes("GIF89a"));

        // Logical Screen Descriptor
        writer.Write((ushort)width);
        writer.Write((ushort)height);
        writer.Write((byte)0xF7); // GCT=1, ColorRes=7 (8 bits), Sort=0, GCTSize=7 (256 colors)
        writer.Write((byte)0x00); // Background color index
        writer.Write((byte)0x00); // Pixel aspect ratio

        // Global Color Table (256 * 3 bytes)
        writer.Write(paletteRgb);

        // NETSCAPE2.0 Infinite Loop Application Extension
        writer.Write((byte)0x21);
        writer.Write((byte)0xFF);
        writer.Write((byte)0x0B);
        writer.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
        writer.Write((byte)0x03);
        writer.Write((byte)0x01);
        writer.Write((ushort)0); // Loop forever
        writer.Write((byte)0x00);

        byte[] previousCanvas = new byte[totalPixels];
        for (int e = 0; e < emittedIndices.Count; e++)
        {
            byte[] curr = quantizedFrames[emittedIndices[e]];
            int delayCs = emittedDelays[e];

            if (e == 0)
            {
                WriteGraphicControlExtension(writer, delayCs, useTransparency: false);
                WriteImageDescriptor(writer, 0, 0, width, height);
                WriteLzwImageData(writer, curr);
                Buffer.BlockCopy(curr, 0, previousCanvas, 0, totalPixels);
            }
            else
            {
                int minX = width, minY = height, maxX = -1, maxY = -1;
                for (int y = 0; y < height; y++)
                {
                    int row = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        int p = row + x;
                        if (curr[p] != previousCanvas[p])
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX < minX)
                {
                    continue;
                }

                int subW = maxX - minX + 1;
                int subH = maxY - minY + 1;
                byte[] subPixels = new byte[subW * subH];

                for (int sy = 0; sy < subH; sy++)
                {
                    int srcRow = (minY + sy) * width + minX;
                    int dstRow = sy * subW;
                    for (int sx = 0; sx < subW; sx++)
                    {
                        byte c = curr[srcRow + sx];
                        subPixels[dstRow + sx] = c == previousCanvas[srcRow + sx] ? (byte)TransparentIndex : c;
                    }
                }

                WriteGraphicControlExtension(writer, delayCs, useTransparency: true);
                WriteImageDescriptor(writer, minX, minY, subW, subH);
                WriteLzwImageData(writer, subPixels);
                Buffer.BlockCopy(curr, 0, previousCanvas, 0, totalPixels);
            }
        }

        // Trailer
        writer.Write((byte)0x3B);
        writer.Flush();

        return new GifEncodeResult(paletteRgb, quantizedFrames, emittedIndices.Count);
    }

    public static void SaveContactSheetPng(
        string outputPath,
        int width,
        int height,
        byte[] paletteRgb,
        IReadOnlyList<byte[]> compositedIndexedFrames,
        int[] sampleFrameIndices)
    {
        int cols = 2;
        int rows = 2;
        int gap = 8;
        int sheetW = cols * width + (cols + 1) * gap;
        int sheetH = rows * height + (rows + 1) * gap;
        byte[] bgra = new byte[sheetW * sheetH * 4];

        // Fill dark border background (#0B1220)
        for (int p = 0; p < sheetW * sheetH; p++)
        {
            int o = p * 4;
            bgra[o] = 0x20;
            bgra[o + 1] = 0x12;
            bgra[o + 2] = 0x0B;
            bgra[o + 3] = 0xFF;
        }

        int count = Math.Min(4, sampleFrameIndices.Length);
        for (int i = 0; i < count; i++)
        {
            int frameIdx = Math.Clamp(sampleFrameIndices[i], 0, compositedIndexedFrames.Count - 1);
            byte[] indexed = compositedIndexedFrames[frameIdx];

            int col = i % cols;
            int row = i / cols;
            int dstX = gap + col * (width + gap);
            int dstY = gap + row * (height + gap);

            for (int y = 0; y < height; y++)
            {
                int srcRow = y * width;
                int dstRow = (dstY + y) * sheetW + dstX;
                for (int x = 0; x < width; x++)
                {
                    int palIdx = indexed[srcRow + x] * 3;
                    int o = (dstRow + x) * 4;
                    bgra[o] = paletteRgb[palIdx + 2];
                    bgra[o + 1] = paletteRgb[palIdx + 1];
                    bgra[o + 2] = paletteRgb[palIdx];
                    bgra[o + 3] = 0xFF;
                }
            }
        }

        var bitmap = BitmapSource.Create(
            sheetW,
            sheetH,
            96.0,
            96.0,
            PixelFormats.Bgra32,
            null,
            bgra,
            sheetW * 4);
        bitmap.Freeze();

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        encoder.Save(fs);
    }

    private static byte[] BuildMedianCutPalette(List<HistBin> bins)
    {
        var palette = new byte[256 * 3];
        if (bins.Count == 0)
        {
            return palette;
        }

        var initialBox = new ColorBox { Bins = bins };
        initialBox.ComputeStats();
        var boxes = new List<ColorBox>(MaxOpaqueColors) { initialBox };

        while (boxes.Count < MaxOpaqueColors)
        {
            int splitIndex = -1;
            double bestScore = -1.0;

            for (int i = 0; i < boxes.Count; i++)
            {
                var box = boxes[i];
                if (box.Bins.Count <= 1 || box.MaxRange <= 0)
                {
                    continue;
                }

                // Favor boxes with wide color span and meaningful sqrt-weighted presence.
                double score = box.MaxRange * box.Weight;
                if (score > bestScore)
                {
                    bestScore = score;
                    splitIndex = i;
                }
            }

            if (splitIndex < 0)
            {
                break;
            }

            ColorBox target = boxes[splitIndex];
            int channel = target.RangeR >= target.RangeG && target.RangeR >= target.RangeB
                ? 0
                : (target.RangeG >= target.RangeB ? 1 : 2);

            target.Bins.Sort((a, b) =>
            {
                double va = channel switch { 0 => a.SumR / a.Count, 1 => a.SumG / a.Count, _ => a.SumB / a.Count };
                double vb = channel switch { 0 => b.SumR / b.Count, 1 => b.SumG / b.Count, _ => b.SumB / b.Count };
                return va.CompareTo(vb);
            });

            double halfWeight = target.Weight * 0.5;
            double accum = 0.0;
            int splitPoint = 1;
            for (int i = 0; i < target.Bins.Count - 1; i++)
            {
                accum += Math.Sqrt(target.Bins[i].Count);
                splitPoint = i + 1;
                if (accum >= halfWeight)
                {
                    break;
                }
            }

            var leftBins = target.Bins.GetRange(0, splitPoint);
            var rightBins = target.Bins.GetRange(splitPoint, target.Bins.Count - splitPoint);

            var leftBox = new ColorBox { Bins = leftBins };
            var rightBox = new ColorBox { Bins = rightBins };
            leftBox.ComputeStats();
            rightBox.ComputeStats();

            boxes[splitIndex] = leftBox;
            boxes.Add(rightBox);
        }

        for (int i = 0; i < boxes.Count && i < MaxOpaqueColors; i++)
        {
            double sr = 0, sg = 0, sb = 0, total = 0;
            foreach (var bin in boxes[i].Bins)
            {
                sr += bin.SumR;
                sg += bin.SumG;
                sb += bin.SumB;
                total += bin.Count;
            }

            if (total > 0)
            {
                palette[i * 3] = (byte)Math.Clamp((int)Math.Round(sr / total), 0, 255);
                palette[i * 3 + 1] = (byte)Math.Clamp((int)Math.Round(sg / total), 0, 255);
                palette[i * 3 + 2] = (byte)Math.Clamp((int)Math.Round(sb / total), 0, 255);
            }
        }

        // Index 255 reserved for transparency.
        palette[TransparentIndex * 3] = 0;
        palette[TransparentIndex * 3 + 1] = 0;
        palette[TransparentIndex * 3 + 2] = 0;

        return palette;
    }

    private static byte[] BuildColorLookupTable(byte[] paletteRgb)
    {
        var lut = new byte[HistSize];
        for (int r5 = 0; r5 < 32; r5++)
        {
            int r = (r5 << 3) | (r5 >> 2);
            for (int g5 = 0; g5 < 32; g5++)
            {
                int g = (g5 << 3) | (g5 >> 2);
                for (int b5 = 0; b5 < 32; b5++)
                {
                    int b = (b5 << 3) | (b5 >> 2);
                    int bestIdx = 0;
                    int bestDist = int.MaxValue;

                    for (int p = 0; p < MaxOpaqueColors; p++)
                    {
                        int po = p * 3;
                        int dr = r - paletteRgb[po];
                        int dg = g - paletteRgb[po + 1];
                        int db = b - paletteRgb[po + 2];
                        int dist = dr * dr + dg * dg + db * db;
                        if (dist < bestDist)
                        {
                            bestDist = dist;
                            bestIdx = p;
                            if (dist == 0) break;
                        }
                    }

                    lut[(r5 << 10) | (g5 << 5) | b5] = (byte)bestIdx;
                }
            }
        }

        return lut;
    }

    private static void WriteGraphicControlExtension(BinaryWriter writer, int delayCs, bool useTransparency)
    {
        writer.Write((byte)0x21);
        writer.Write((byte)0xF9);
        writer.Write((byte)0x04);
        // DisposalMethod = 1 (Do Not Dispose -> bit 2 = 0x04), TransparentFlag = bit 0
        byte packed = useTransparency ? (byte)0x05 : (byte)0x04;
        writer.Write(packed);
        writer.Write((ushort)Math.Clamp(delayCs, 2, 65535));
        writer.Write(useTransparency ? (byte)TransparentIndex : (byte)0x00);
        writer.Write((byte)0x00);
    }

    private static void WriteImageDescriptor(BinaryWriter writer, int left, int top, int width, int height)
    {
        writer.Write((byte)0x2C);
        writer.Write((ushort)left);
        writer.Write((ushort)top);
        writer.Write((ushort)width);
        writer.Write((ushort)height);
        writer.Write((byte)0x00); // No local color table, not interlaced
    }

    private static void WriteLzwImageData(BinaryWriter writer, byte[] indices)
    {
        const int minCodeSize = 8;
        const int clearCode = 1 << minCodeSize;     // 256
        const int eoiCode = clearCode + 1;          // 257
        const int maxTableSize = 4096;

        writer.Write((byte)minCodeSize);

        var bitWriter = new LzwSubBlockWriter(writer);
        var dict = new Dictionary<int, int>(4096);

        int codeSize = minCodeSize + 1;
        int nextCode = eoiCode + 1;
        int maxCode = 1 << codeSize;

        bitWriter.WriteBits(clearCode, codeSize);

        if (indices.Length == 0)
        {
            bitWriter.WriteBits(eoiCode, codeSize);
            bitWriter.Flush();
            return;
        }

        int prefix = indices[0];
        for (int i = 1; i < indices.Length; i++)
        {
            int k = indices[i];
            int key = (prefix << 8) | k;

            if (dict.TryGetValue(key, out int existingCode))
            {
                prefix = existingCode;
            }
            else
            {
                bitWriter.WriteBits(prefix, codeSize);

                if (nextCode < maxTableSize)
                {
                    dict[key] = nextCode++;
                    if (nextCode > maxCode && codeSize < 12)
                    {
                        codeSize++;
                        maxCode = 1 << codeSize;
                    }
                }
                else
                {
                    bitWriter.WriteBits(clearCode, codeSize);
                    dict.Clear();
                    codeSize = minCodeSize + 1;
                    nextCode = eoiCode + 1;
                    maxCode = 1 << codeSize;
                }

                prefix = k;
            }
        }

        bitWriter.WriteBits(prefix, codeSize);
        bitWriter.WriteBits(eoiCode, codeSize);
        bitWriter.Flush();
    }

    private sealed class LzwSubBlockWriter
    {
        private readonly BinaryWriter _writer;
        private readonly byte[] _block = new byte[255];
        private int _blockLen;
        private int _bitBuffer;
        private int _bitCount;

        public LzwSubBlockWriter(BinaryWriter writer)
        {
            _writer = writer;
        }

        public void WriteBits(int code, int bitWidth)
        {
            _bitBuffer |= code << _bitCount;
            _bitCount += bitWidth;

            while (_bitCount >= 8)
            {
                EmitByte((byte)(_bitBuffer & 0xFF));
                _bitBuffer >>= 8;
                _bitCount -= 8;
            }
        }

        public void Flush()
        {
            if (_bitCount > 0)
            {
                EmitByte((byte)(_bitBuffer & 0xFF));
                _bitBuffer = 0;
                _bitCount = 0;
            }

            if (_blockLen > 0)
            {
                _writer.Write((byte)_blockLen);
                _writer.Write(_block, 0, _blockLen);
                _blockLen = 0;
            }

            _writer.Write((byte)0x00); // Block terminator
        }

        private void EmitByte(byte b)
        {
            _block[_blockLen++] = b;
            if (_blockLen == 255)
            {
                _writer.Write((byte)255);
                _writer.Write(_block, 0, 255);
                _blockLen = 0;
            }
        }
    }
}
