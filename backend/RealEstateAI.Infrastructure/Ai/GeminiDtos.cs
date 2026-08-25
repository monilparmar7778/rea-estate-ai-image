using System.Text.Json.Serialization;

namespace RealEstateAI.Infrastructure.Ai;

// Minimal subset of the Gemini generateContent REST API - see
// https://ai.google.dev/api/generate-content

internal record GeminiPart([property: JsonPropertyName("text")] string Text);

internal record GeminiContent(
    [property: JsonPropertyName("role")] string? Role,
    [property: JsonPropertyName("parts")] List<GeminiPart> Parts);

internal record GeminiGenerationConfig(
    [property: JsonPropertyName("temperature")] double Temperature,
    [property: JsonPropertyName("maxOutputTokens")] int MaxOutputTokens,
    [property: JsonPropertyName("responseMimeType")] string? ResponseMimeType = null);

internal record GeminiRequest(
    [property: JsonPropertyName("contents")] List<GeminiContent> Contents,
    [property: JsonPropertyName("systemInstruction")] GeminiContent? SystemInstruction,
    [property: JsonPropertyName("generationConfig")] GeminiGenerationConfig? GenerationConfig);

internal record GeminiCandidate([property: JsonPropertyName("content")] GeminiContent? Content);

internal record GeminiUsageMetadata(
    [property: JsonPropertyName("promptTokenCount")] int PromptTokenCount,
    [property: JsonPropertyName("candidatesTokenCount")] int CandidatesTokenCount,
    [property: JsonPropertyName("totalTokenCount")] int TotalTokenCount);

internal record GeminiResponse(
    [property: JsonPropertyName("candidates")] List<GeminiCandidate>? Candidates,
    [property: JsonPropertyName("usageMetadata")] GeminiUsageMetadata? UsageMetadata);
