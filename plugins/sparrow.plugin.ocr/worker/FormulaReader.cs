using System.Text;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OpenCvSharp;

namespace Sparrow.Ocr.Worker;

/// <summary>一张公式图的识别结果。</summary>
internal readonly record struct FormulaReading(string Latex, float Score);

/// <summary>
/// 公式识别：Pix2Text MFR 1.5（encoder + decoder 两个 ONNX，MIT）。
///
/// 链路与验证过的探针一致：
///   1. 深底浅字先反色；
///   2. 按内容裁剪，四周留约 1/3 高度的空白；
///   3. 缩放到 384×384（bicubic），归一化到 [-1,1]；
///   4. encoder 出隐藏状态，decoder 逐个 token 贪心解码；
///   5. tokenizer.json 是 ByteLevel，按字节表还原成 UTF-8。
///
/// 解码器的每次输入是完整序列（模型没有带 KV cache 的 decoder 变体），
/// 所以 token 越多越慢；这是模型本身的形状，不是这里的实现选择。
/// </summary>
internal sealed class FormulaReader : IDisposable
{
    private const int Side = 384;
    private const long StartToken = 1;   // <s>
    private const long EndToken = 2;     // </s>
    private const int LastSpecialToken = 4; // <pad> <s> </s> <unk> <mask>
    private const int MaxTokens = 400;

    private readonly InferenceSession _encoder;
    private readonly InferenceSession _decoder;
    private readonly Dictionary<int, string> _tokens;
    private readonly Dictionary<char, byte> _charToByte;

    private FormulaReader(InferenceSession encoder, InferenceSession decoder,
        Dictionary<int, string> tokens, Dictionary<char, byte> charToByte)
    {
        _encoder = encoder;
        _decoder = decoder;
        _tokens = tokens;
        _charToByte = charToByte;
    }

    /// <summary>模型目录里有三件套就算可加载；缺文件时把原因写进 error。</summary>
    public static bool IsAvailable(string folder, out string error)
    {
        if (!File.Exists(Path.Combine(folder, "encoder_model.onnx")))
        {
            error = $"缺少公式识别模型（{folder}）";
            return false;
        }

        if (!File.Exists(Path.Combine(folder, "decoder_model.onnx"))
            || !File.Exists(Path.Combine(folder, "tokenizer.json")))
        {
            error = $"公式识别模型不完整（{folder}）";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static FormulaReader Load(string folder)
    {
        if (!IsAvailable(folder, out var error))
            throw new InvalidOperationException(error);

        var (tokens, charToByte) = LoadTokenizer(Path.Combine(folder, "tokenizer.json"));

        // 公式识别是交互式请求，不占满全部核心；解码本身是串行的。
        var options = new SessionOptions
        {
            InterOpNumThreads = 1,
            IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2)
        };

        var encoder = new InferenceSession(
            Path.Combine(folder, "encoder_model.onnx"), options);
        var decoder = new InferenceSession(
            Path.Combine(folder, "decoder_model.onnx"), options);

        return new FormulaReader(encoder, decoder, tokens, charToByte);
    }

    /// <summary>识别一张图；失败抛异常，由调用方转成错误帧。</summary>
    public FormulaReading Read(byte[] imageBytes)
    {
        var pixels = Preprocess(imageBytes);
        var encoderInputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor(
                "pixel_values",
                new DenseTensor<float>(pixels, [1, 3, Side, Side]))
        };

        using var encoded = _encoder.Run(encoderInputs);
        var hidden = encoded[0].AsTensor<float>();

        var ids = new List<long> { StartToken };
        var scores = new List<double>();

        for (var step = 0; step < MaxTokens; step++)
        {
            var decoderInputs = new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor(
                    "input_ids",
                    new DenseTensor<long>(ids.ToArray(), [1, ids.Count])),
                NamedOnnxValue.CreateFromTensor("encoder_hidden_states", hidden)
            };

            using var decoded = _decoder.Run(decoderInputs);
            var logits = decoded[0].AsTensor<float>();

            var last = logits.Dimensions[1] - 1;
            var vocabulary = logits.Dimensions[2];

            var best = 0;
            var max = float.NegativeInfinity;
            var bestLogit = float.NegativeInfinity;

            for (var v = 0; v < vocabulary; v++)
            {
                var value = logits[0, last, v];
                if (value > max)
                    max = value;
                if (value > bestLogit)
                {
                    bestLogit = value;
                    best = v;
                }
            }

            if (best == EndToken)
                break;

            var sum = 0d;
            for (var v = 0; v < vocabulary; v++)
                sum += Math.Exp(logits[0, last, v] - max);

            scores.Add(Math.Exp(bestLogit - max) / sum);
            ids.Add(best);
        }

        var latex = Decode(ids);
        var score = scores.Count > 0
            ? (float)Math.Exp(scores.Average(p => Math.Log(Math.Max(p, 1e-9))))
            : 0f;

        return new FormulaReading(latex, score);
    }

    /// <summary>
    /// 反色 → 内容裁剪 → 等比缩放到 384 的最长边并补白 → [-1,1] → CHW。
    ///
    /// 不直接拉伸成 384×384：宽公式被压扁后字形比例改变，实测会多出
    /// <c>\;</c> 这类间距噪声；等比缩放 + 白边填充的输出更干净。
    /// </summary>
    private static float[] Preprocess(byte[] imageBytes)
    {
        using var original = Cv2.ImDecode(imageBytes, ImreadModes.Color);

        if (original.Empty())
            throw new InvalidOperationException("无法解码公式图片");

        var inverted = Cv2.Mean(original).Val0 < 127;
        using var work = new Mat();
        if (inverted)
            Cv2.BitwiseNot(original, work);
        else
            original.CopyTo(work);

        using var gray = new Mat();
        Cv2.CvtColor(work, gray, ColorConversionCodes.BGR2GRAY);

        using var mask = new Mat();
        Cv2.Threshold(gray, mask, 200, 255, ThresholdTypes.BinaryInv);

        using var content = new Mat();
        Cv2.FindNonZero(mask, content);

        var bounds = content.Empty()
            ? new Rect(0, 0, work.Width, work.Height)
            : Cv2.BoundingRect(content);

        var pad = Math.Max(4, bounds.Height / 3);
        var x = Math.Max(0, bounds.X - pad);
        var y = Math.Max(0, bounds.Y - pad);
        var right = Math.Min(work.Width, bounds.X + bounds.Width + pad);
        var bottom = Math.Min(work.Height, bounds.Y + bounds.Height + pad);

        using var crop = new Mat(work, new Rect(x, y, Math.Max(1, right - x), Math.Max(1, bottom - y)));

        // 等比缩放到最长边 384，其余补白，保持字形宽高比
        var scale = Side / (double)Math.Max(crop.Width, crop.Height);
        var width = Math.Max(1, (int)Math.Round(crop.Width * scale));
        var height = Math.Max(1, (int)Math.Round(crop.Height * scale));

        using var resized = new Mat();
        Cv2.Resize(crop, resized, new Size(width, height), interpolation: InterpolationFlags.Cubic);

        using var canvas = new Mat(new Size(Side, Side), MatType.CV_8UC3, Scalar.All(255));
        using (var roi = new Mat(canvas, new Rect(0, 0, width, height)))
            resized.CopyTo(roi);

        using var rgb = new Mat();
        Cv2.CvtColor(canvas, rgb, ColorConversionCodes.BGR2RGB);

        var values = new float[3 * Side * Side];
        var pixels = rgb.GetGenericIndexer<Vec3b>();

        for (var row = 0; row < Side; row++)
        for (var column = 0; column < Side; column++)
        {
            var pixel = pixels[row, column];
            var offset = row * Side + column;
            values[offset] = (pixel.Item0 / 255f - 0.5f) / 0.5f;
            values[Side * Side + offset] = (pixel.Item1 / 255f - 0.5f) / 0.5f;
            values[2 * Side * Side + offset] = (pixel.Item2 / 255f - 0.5f) / 0.5f;
        }

        return values;
    }

    private string Decode(List<long> ids)
    {
        var bytes = new List<byte>(ids.Count * 2);

        foreach (var id in ids)
        {
            if (id <= LastSpecialToken)
                continue;

            if (!_tokens.TryGetValue((int)id, out var token))
                continue;

            foreach (var character in token)
            {
                if (_charToByte.TryGetValue(character, out var value))
                    bytes.Add(value);
            }
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    /// <summary>tokenizer.json 是 ByteLevel：model.vocab + GPT-2 的字节映射。</summary>
    private static (Dictionary<int, string>, Dictionary<char, byte>) LoadTokenizer(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var vocabulary = document.RootElement.GetProperty("model").GetProperty("vocab");

        var tokens = new Dictionary<int, string>();
        foreach (var property in vocabulary.EnumerateObject())
            tokens[property.Value.GetInt32()] = property.Name;

        // GPT-2 的 byte -> 可见字符，反过来用
        var source = new List<int>();
        for (var b = '!'; b <= '~'; b++) source.Add(b);
        for (var b = 0xA1; b <= 0xAC; b++) source.Add(b);
        for (var b = 0xAE; b <= 0xFF; b++) source.Add(b);

        var mapped = new List<int>(source);
        var next = 0;
        for (var b = 0; b < 256; b++)
        {
            if (source.Contains(b))
                continue;
            source.Add(b);
            mapped.Add(256 + next++);
        }

        var charToByte = new Dictionary<char, byte>();
        for (var i = 0; i < source.Count; i++)
            charToByte[(char)mapped[i]] = (byte)source[i];

        return (tokens, charToByte);
    }

    public void Dispose()
    {
        _decoder.Dispose();
        _encoder.Dispose();
    }
}
