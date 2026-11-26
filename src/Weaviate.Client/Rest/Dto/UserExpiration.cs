using System.Text.Json.Serialization;

namespace Weaviate.Client.Rest.Dto;

// The spec defines these request bodies inline, so the generator gives them unstable names.

/// <summary>
/// Request body for POST /users/db/{user_id}.
/// </summary>
internal record UserCreateRequest
{
    /// <summary>
    /// When the user's API key expires.
    /// </summary>
    [JsonPropertyName("expiresAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ExpiresAt { get; init; }
}

/// <summary>
/// Request body for PUT /users/db/{user_id}/expiration.
/// </summary>
internal record UserExpirationRequest
{
    /// <summary>
    /// When the user's API key expires.
    /// </summary>
    [JsonPropertyName("expiresAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>
    /// Set to <c>true</c> to remove the expiration.
    /// </summary>
    [JsonPropertyName("neverExpires")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? NeverExpires { get; init; }
}
