using System.Text.Json;

var modelPath = args.Length > 0 ? args[0] : "mayper.json";
if (!File.Exists(modelPath))
{
    throw new FileNotFoundException(
        $"Model file '{modelPath}' was not found. Export mayper.pt with export_checkpoint.py first.",
        modelPath);
}

var model = ModelWeights.Load(modelPath);
var random = Random.Shared;
var context = new List<int> { 0 };
var generated = new List<string>(ModelConfig.GenerationLength + 1) { model.Chars[0] };

for (var step = 0; step < ModelConfig.GenerationLength; step++)
{
    var tokens = context.Skip(Math.Max(0, context.Count - ModelConfig.BlockSize)).ToArray();
    var logits = Forward(tokens, model);
    var nextToken = Sample(logits, random);
    context.Add(nextToken);
    generated.Add(model.Chars[nextToken]);
}

Console.WriteLine(string.Concat(generated));

static float[] Forward(int[] tokens, ModelWeights weights)
{
    var sequenceLength = tokens.Length;
    var input = new float[sequenceLength][];
    for (var position = 0; position < sequenceLength; position++)
    {
        var token = tokens[position];
        if ((uint)token >= (uint)weights.Chars.Length)
        {
            throw new InvalidDataException($"Token index {token} is outside the vocabulary.");
        }

        var values = new float[ModelConfig.EmbeddingSize];
        var tokenOffset = token * ModelConfig.EmbeddingSize;
        var positionOffset = position * ModelConfig.EmbeddingSize;
        for (var feature = 0; feature < ModelConfig.EmbeddingSize; feature++)
        {
            values[feature] = weights.TokenEmbedding[tokenOffset + feature]
                + weights.PositionEmbedding[positionOffset + feature];
        }

        input[position] = values;
    }

    var normalized = new float[sequenceLength][];
    var projections = new float[sequenceLength][];
    for (var position = 0; position < sequenceLength; position++)
    {
        normalized[position] = LayerNorm(input[position], weights.LayerNorm1Scale, weights.LayerNorm1Bias);
        projections[position] = Linear(
            normalized[position],
            weights.AttentionInputWeight,
            weights.AttentionInputBias,
            ModelConfig.EmbeddingSize,
            ModelConfig.EmbeddingSize * 3);
    }

    var afterAttention = new float[sequenceLength][];
    for (var position = 0; position < sequenceLength; position++)
    {
        var attended = new float[ModelConfig.EmbeddingSize];
        for (var head = 0; head < ModelConfig.HeadCount; head++)
        {
            var scores = new float[position + 1];
            var maxScore = float.NegativeInfinity;
            for (var keyPosition = 0; keyPosition <= position; keyPosition++)
            {
                var score = 0f;
                var queryOffset = head * ModelConfig.HeadSize;
                var keyOffset = ModelConfig.EmbeddingSize + head * ModelConfig.HeadSize;
                for (var feature = 0; feature < ModelConfig.HeadSize; feature++)
                {
                    score += projections[position][queryOffset + feature]
                        * projections[keyPosition][keyOffset + feature];
                }

                score /= MathF.Sqrt(ModelConfig.HeadSize);
                scores[keyPosition] = score;
                maxScore = Math.Max(maxScore, score);
            }

            var denominator = 0f;
            for (var keyPosition = 0; keyPosition <= position; keyPosition++)
            {
                scores[keyPosition] = MathF.Exp(scores[keyPosition] - maxScore);
                denominator += scores[keyPosition];
            }

            for (var keyPosition = 0; keyPosition <= position; keyPosition++)
            {
                var probability = scores[keyPosition] / denominator;
                var valueOffset = ModelConfig.EmbeddingSize * 2 + head * ModelConfig.HeadSize;
                var outputOffset = head * ModelConfig.HeadSize;
                for (var feature = 0; feature < ModelConfig.HeadSize; feature++)
                {
                    attended[outputOffset + feature] += probability
                        * projections[keyPosition][valueOffset + feature];
                }
            }
        }

        var attentionOutput = Linear(
            attended,
            weights.AttentionOutputWeight,
            weights.AttentionOutputBias,
            ModelConfig.EmbeddingSize,
            ModelConfig.EmbeddingSize);
        var residual = new float[ModelConfig.EmbeddingSize];
        for (var feature = 0; feature < ModelConfig.EmbeddingSize; feature++)
        {
            residual[feature] = input[position][feature] + attentionOutput[feature];
        }

        var ffnInput = LayerNorm(residual, weights.LayerNorm2Scale, weights.LayerNorm2Bias);
        var hidden = Linear(
            ffnInput,
            weights.FfnFirstWeight,
            weights.FfnFirstBias,
            ModelConfig.EmbeddingSize,
            ModelConfig.EmbeddingSize * 2);
        for (var feature = 0; feature < hidden.Length; feature++)
        {
            hidden[feature] = Math.Max(0, hidden[feature]);
        }

        var ffnOutput = Linear(
            hidden,
            weights.FfnSecondWeight,
            weights.FfnSecondBias,
            ModelConfig.EmbeddingSize * 2,
            ModelConfig.EmbeddingSize);
        for (var feature = 0; feature < ModelConfig.EmbeddingSize; feature++)
        {
            residual[feature] += ffnOutput[feature];
        }

        afterAttention[position] = residual;
    }

    return Linear(
        afterAttention[^1],
        weights.HeadWeight,
        weights.HeadBias,
        ModelConfig.EmbeddingSize,
        weights.Chars.Length);
}

static float[] LayerNorm(float[] input, float[] scale, float[] bias)
{
    var mean = 0f;
    for (var i = 0; i < input.Length; i++)
    {
        mean += input[i];
    }

    mean /= input.Length;
    var variance = 0f;
    for (var i = 0; i < input.Length; i++)
    {
        var difference = input[i] - mean;
        variance += difference * difference;
    }

    variance /= input.Length;
    var inverseStdDev = 1f / MathF.Sqrt(variance + ModelConfig.LayerNormEpsilon);
    var result = new float[input.Length];
    for (var i = 0; i < input.Length; i++)
    {
        result[i] = (input[i] - mean) * inverseStdDev * scale[i] + bias[i];
    }

    return result;
}

static float[] Linear(float[] input, float[] matrix, float[] bias, int inputSize, int outputSize)
{
    var output = new float[outputSize];
    for (var row = 0; row < outputSize; row++)
    {
        var sum = bias[row];
        var rowOffset = row * inputSize;
        for (var column = 0; column < inputSize; column++)
        {
            sum += matrix[rowOffset + column] * input[column];
        }

        output[row] = sum;
    }

    return output;
}

static int Sample(float[] logits, Random random)
{
    var maxLogit = logits.Max();
    var total = 0d;
    var probabilities = new double[logits.Length];
    for (var i = 0; i < logits.Length; i++)
    {
        probabilities[i] = Math.Exp(logits[i] - maxLogit);
        total += probabilities[i];
    }

    var sample = random.NextDouble() * total;
    for (var i = 0; i < probabilities.Length; i++)
    {
        sample -= probabilities[i];
        if (sample < 0)
        {
            return i;
        }
    }

    return probabilities.Length - 1;
}

static class ModelConfig
{
    public const int BlockSize = 32;
    public const int EmbeddingSize = 64;
    public const int HeadCount = 4;
    public const int HeadSize = EmbeddingSize / HeadCount;
    public const int GenerationLength = 200;
    public const float LayerNormEpsilon = 1e-5f;
}

sealed class ModelWeights
{
    public required string[] Chars { get; init; }
    public required float[] TokenEmbedding { get; init; }
    public required float[] PositionEmbedding { get; init; }
    public required float[] AttentionInputWeight { get; init; }
    public required float[] AttentionInputBias { get; init; }
    public required float[] AttentionOutputWeight { get; init; }
    public required float[] AttentionOutputBias { get; init; }
    public required float[] FfnFirstWeight { get; init; }
    public required float[] FfnFirstBias { get; init; }
    public required float[] FfnSecondWeight { get; init; }
    public required float[] FfnSecondBias { get; init; }
    public required float[] LayerNorm1Scale { get; init; }
    public required float[] LayerNorm1Bias { get; init; }
    public required float[] LayerNorm2Scale { get; init; }
    public required float[] LayerNorm2Bias { get; init; }
    public required float[] HeadWeight { get; init; }
    public required float[] HeadBias { get; init; }

    public static ModelWeights Load(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var chars = root.GetProperty("chars")
            .EnumerateArray()
            .Select(item => item.GetString()
                ?? throw new InvalidDataException("Vocabulary entries must be strings."))
            .ToArray();
        var weights = root.GetProperty("weights");

        float[] Read(string name) => weights.GetProperty(name)
            .EnumerateArray()
            .Select(item => item.GetSingle())
            .ToArray();

        var result = new ModelWeights
        {
            Chars = chars,
            TokenEmbedding = Read("tok_emb.weight"),
            PositionEmbedding = Read("pos_emb.weight"),
            AttentionInputWeight = Read("attn.in_proj_weight"),
            AttentionInputBias = Read("attn.in_proj_bias"),
            AttentionOutputWeight = Read("attn.out_proj.weight"),
            AttentionOutputBias = Read("attn.out_proj.bias"),
            FfnFirstWeight = Read("ffn.0.weight"),
            FfnFirstBias = Read("ffn.0.bias"),
            FfnSecondWeight = Read("ffn.2.weight"),
            FfnSecondBias = Read("ffn.2.bias"),
            LayerNorm1Scale = Read("ln1.weight"),
            LayerNorm1Bias = Read("ln1.bias"),
            LayerNorm2Scale = Read("ln2.weight"),
            LayerNorm2Bias = Read("ln2.bias"),
            HeadWeight = Read("head.weight"),
            HeadBias = Read("head.bias"),
        };
        result.Validate();
        return result;
    }

    private void Validate()
    {
        if (Chars.Length == 0)
        {
            throw new InvalidDataException("The vocabulary must not be empty.");
        }

        RequireLength(TokenEmbedding, Chars.Length * ModelConfig.EmbeddingSize, "tok_emb.weight");
        RequireLength(PositionEmbedding, ModelConfig.BlockSize * ModelConfig.EmbeddingSize, "pos_emb.weight");
        RequireLength(AttentionInputWeight, ModelConfig.EmbeddingSize * ModelConfig.EmbeddingSize * 3, "attn.in_proj_weight");
        RequireLength(AttentionInputBias, ModelConfig.EmbeddingSize * 3, "attn.in_proj_bias");
        RequireLength(AttentionOutputWeight, ModelConfig.EmbeddingSize * ModelConfig.EmbeddingSize, "attn.out_proj.weight");
        RequireLength(AttentionOutputBias, ModelConfig.EmbeddingSize, "attn.out_proj.bias");
        RequireLength(FfnFirstWeight, ModelConfig.EmbeddingSize * ModelConfig.EmbeddingSize * 2, "ffn.0.weight");
        RequireLength(FfnFirstBias, ModelConfig.EmbeddingSize * 2, "ffn.0.bias");
        RequireLength(FfnSecondWeight, ModelConfig.EmbeddingSize * ModelConfig.EmbeddingSize * 2, "ffn.2.weight");
        RequireLength(FfnSecondBias, ModelConfig.EmbeddingSize, "ffn.2.bias");
        RequireLength(LayerNorm1Scale, ModelConfig.EmbeddingSize, "ln1.weight");
        RequireLength(LayerNorm1Bias, ModelConfig.EmbeddingSize, "ln1.bias");
        RequireLength(LayerNorm2Scale, ModelConfig.EmbeddingSize, "ln2.weight");
        RequireLength(LayerNorm2Bias, ModelConfig.EmbeddingSize, "ln2.bias");
        RequireLength(HeadWeight, Chars.Length * ModelConfig.EmbeddingSize, "head.weight");
        RequireLength(HeadBias, Chars.Length, "head.bias");
    }

    private static void RequireLength(float[] values, int expected, string name)
    {
        if (values.Length != expected)
        {
            throw new InvalidDataException(
                $"Weight '{name}' has {values.Length} values; expected {expected}.");
        }
    }
}
