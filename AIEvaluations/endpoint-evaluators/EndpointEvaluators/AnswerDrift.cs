using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Azure.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace EndpointEvaluators;

public class AnswerDrift(HttpClient foundry, TokenCredential credential, ILogger<AnswerDrift> logger)
{
    private const string InputType = "search_document";
    private static readonly string EmbeddingModel = Environment.GetEnvironmentVariable("EMBEDDING_DEPLOYMENT_NAME")!;

    [Function("answer-drift")]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "answer-drift")] HttpRequest req)
    {
        var stopwatch = Stopwatch.StartNew();
        JsonNode? body;
        try
        {
            body = await JsonNode.ParseAsync(req.Body);
        }
        catch (JsonException)
        {
            return Error(400, "Request body must be valid JSON");
        }

        logger.LogInformation("answer-drift request: {Request}", JsonSerializer.Serialize(body));

        if (body?["schema_version"]?.ToString() != "0.0.2")
            return Error(400, "Expected schema_version 0.0.2");

        if (body["threshold"]?.GetValueKind() != JsonValueKind.Number)
            return Error(400, "threshold must be a number");

        var threshold = body["threshold"]!.GetValue<double>();
        var answer = GetAnswer(body);
        var groundTruth = body["context"]?["ground_truth"]?.ToString();

        if (string.IsNullOrWhiteSpace(answer))
            return Skipped("No assistant answer in messages.");

        if (string.IsNullOrWhiteSpace(groundTruth))
            return Skipped("No ground_truth in context.");

        JsonNode result;
        try
        {
            result = await EmbedAsync([answer, groundTruth]);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError("answer-drift error: embedding call failed with {Status} after {ElapsedMs} ms: {Details}", ex.StatusCode, stopwatch.ElapsedMilliseconds, ex.Message);
            return Error(502, "Embedding call failed");
        }

        var vectors = result["embeddings"]!["float"].Deserialize<float[][]>()!;
        var tokens = result["meta"]?["billed_units"]?["input_tokens"]?.GetValue<int>();

        var cosine = TensorPrimitives.CosineSimilarity(vectors[0], vectors[1]);
        var score = Math.Clamp(cosine, 0, 1);
        var passed = score >= threshold;
        var label = passed ? "close" : score < 0.3 ? "unrelated" : "drift";

        logger.LogInformation("answer-drift completed: score {Score}, label {Label} in {ElapsedMs} ms", score, label, stopwatch.ElapsedMilliseconds);

        return new OkObjectResult(new
        {
            status = "completed",
            score,
            passed,
            reason = passed ? "The answer stays close to the reference." : "The answer drifts from the reference.",
            label,
            properties = new
            {
                cosine_raw = cosine,
                embedding_model = EmbeddingModel,
                dimensions = vectors[0].Length,
                input_type = InputType,
            },
            usage = tokens is null ? null : new { prompt_tokens = tokens, total_tokens = tokens },
            model = EmbeddingModel,
        });
    }

    // Cohere models are served on their own route, not on /openai/v1/. It requires Content-Length, which JsonContent does not send.
    private async Task<JsonNode> EmbedAsync(string[] texts)
    {
        var token = await credential.GetTokenAsync(new TokenRequestContext(["https://ai.azure.com/.default"]), default);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/providers/cohere/v2/embed")
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token.Token) },
            Content = new StringContent(JsonSerializer.Serialize(new { model = EmbeddingModel, texts, input_type = InputType, embedding_types = new[] { "float" } }), Encoding.UTF8, "application/json"),
        };

        using var response = await foundry.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(await response.Content.ReadAsStringAsync(), null, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    }

    private static string? GetAnswer(JsonNode body)
    {
        var messages = body["messages"]?.AsArray() ?? [];
        var target = body["evaluation_target"];
        var start = target?["type"]?.ToString() == "last_turn"
            ? target["response_start_index"]?.GetValue<int>() ?? 0
            : 0;

        var finalAnswer = messages.Skip(start).LastOrDefault(m => m?["role"]?.ToString() == "assistant");
        var texts = finalAnswer?["content"]?.AsArray()
            .Where(part => part?["type"]?.ToString() == "text")
            .Select(part => part?["text"]?.ToString());

        return texts is null ? null : string.Join(" ", texts);
    }

    private OkObjectResult Skipped(string reason)
    {
        logger.LogInformation("answer-drift skipped: {Reason}", reason);
        return new OkObjectResult(new { status = "skipped", reason });
    }

    private ObjectResult Error(int status, string message)
    {
        logger.LogWarning("answer-drift error {Status}: {Message}", status, message);
        return new ObjectResult(new { error = new { code = status.ToString(), message } }) { StatusCode = status };
    }
}
