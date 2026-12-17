using Weaviate.Client.Internal;
using Weaviate.Client.Models;
using Boost = Weaviate.Client.Models.Boost;
using Rerank = Weaviate.Client.Models.Rerank;
using V1 = Weaviate.Client.Grpc.Protobuf.V1;

namespace Weaviate.Client.Grpc;

/// <summary>
/// The weaviate grpc client class
/// </summary>
internal partial class WeaviateGrpcClient
{
    /// <summary>
    /// Sets the if not null using the specified setter
    /// </summary>
    /// <typeparam name="T">The </typeparam>
    /// <param name="setter">The setter</param>
    /// <param name="value">The value</param>
    private static void SetIfNotNull<T>(Action<T> setter, T? value)
        where T : struct
    {
        if (value.HasValue)
            setter(value.Value);
    }

    /// <summary>
    /// Bases the search request using the specified collection
    /// </summary>
    /// <param name="collection">The collection</param>
    /// <param name="filters">The filters</param>
    /// <param name="sort">The sort</param>
    /// <param name="autoLimit">The auto limit</param>
    /// <param name="limit">The limit</param>
    /// <param name="offset">The offset</param>
    /// <param name="groupBy">The group by</param>
    /// <param name="rerank">The rerank</param>
    /// <param name="boost">The boost</param>
    /// <param name="after">The after</param>
    /// <param name="tenant">The tenant</param>
    /// <param name="consistencyLevel">The consistency level</param>
    /// <param name="singlePrompt">The single prompt</param>
    /// <param name="groupedTask">The grouped task</param>
    /// <param name="returnProperties">The return properties</param>
    /// <param name="returnMetadata">The return metadata</param>
    /// <param name="includeVectors">The include vectors</param>
    /// <param name="returnReferences">The return references</param>
    /// <returns>The request</returns>
    private static V1.SearchRequest BaseSearchRequest(
        string collection,
        Filter? filters = null,
        IEnumerable<Sort>? sort = null,
        uint? autoLimit = null,
        uint? limit = null,
        uint? offset = null,
        GroupByRequest? groupBy = null,
        Rerank? rerank = null,
        Boost? boost = null,
        Guid? after = null,
        string? tenant = null,
        ConsistencyLevels? consistencyLevel = null,
        SinglePrompt? singlePrompt = null,
        GroupedTask? groupedTask = null,
        AutoArray<string>? returnProperties = null,
        MetadataQuery? returnMetadata = null,
        VectorQuery? includeVectors = null,
        IList<QueryReference>? returnReferences = null
    )
    {
        var metadataRequest = new V1.MetadataRequest()
        {
            Uuid = true,
            LastUpdateTimeUnix = returnMetadata?.LastUpdateTime ?? false,
            CreationTimeUnix = returnMetadata?.CreationTime ?? false,
            Certainty = returnMetadata?.Certainty ?? false,
            Distance = returnMetadata?.Distance ?? false,
            Score = returnMetadata?.Score ?? false,
            ExplainScore = returnMetadata?.ExplainScore ?? false,
            IsConsistent = returnMetadata?.IsConsistent ?? false,
            QueryProfile = returnMetadata?.QueryProfile ?? false,
            Vector =
                ((includeVectors?.Vectors) == null || includeVectors.Vectors.Length == 0)
                && (includeVectors?.Vectors != null),
            Vectors = { includeVectors?.Vectors ?? [] },
        };

        var request = new V1.SearchRequest()
        {
            Collection = collection,
            Filters = filters?.InternalFilter,
#pragma warning disable CS0612 // Type or member is obsolete
            Uses123Api = true,
            Uses125Api = true,
#pragma warning restore CS0612 // Type or member is obsolete
            Uses127Api = true,
            GroupBy = groupBy is not null
                ? new V1.GroupBy()
                {
                    Path = { groupBy.PropertyName.Decapitalize() },
                    NumberOfGroups = Convert.ToInt32(groupBy.NumberOfGroups),
                    ObjectsPerGroup = Convert.ToInt32(groupBy.ObjectsPerGroup),
                }
                : null,
            Metadata = metadataRequest,
            Properties = MakePropsRequest(returnProperties?.ToArray(), returnReferences),
            Tenant = tenant ?? string.Empty,
            Rerank = rerank is not null
                ? new()
                {
                    Property = rerank?.Property ?? string.Empty,
                    Query = rerank?.Query ?? string.Empty,
                }
                : null,
            Boost = BuildBoost(boost),
            Generative =
                (singlePrompt is null && groupedTask is null)
                    ? null
                    : new V1.GenerativeSearch()
                    {
                        Single = singlePrompt is not null
                            ? new V1.GenerativeSearch.Types.Single()
                            {
                                Prompt = singlePrompt.Prompt,
                                Debug = singlePrompt.Debug,
                                Queries =
                                {
                                    singlePrompt.Provider is null
                                        ? []
                                        : [GetGenerativeProvider(singlePrompt.Provider)],
                                },
                            }
                            : null,
                        Grouped = groupedTask is not null
                            ? new V1.GenerativeSearch.Types.Grouped()
                            {
                                Task = groupedTask.Task,
                                Properties =
                                    groupedTask.Properties.Length != 0
                                        ? new V1.TextArray { Values = { groupedTask.Properties } }
                                        : null,
                                Debug = groupedTask.Debug,
                                Queries =
                                {
                                    groupedTask.Provider is null
                                        ? []
                                        : [GetGenerativeProvider(groupedTask.Provider)],
                                },
                            }
                            : null,
                    },
        };

        if (consistencyLevel.HasValue)
        {
            request.ConsistencyLevel = MapConsistencyLevel(consistencyLevel.Value);
        }

        if (after.HasValue)
        {
            request.After = after.ToString();
        }
        if (sort is not null)
        {
            request.SortBy.AddRange(sort.Select(s => s.InternalSort));
        }
        if (autoLimit.HasValue)
        {
            request.Autocut = autoLimit.Value;
        }
        if (offset.HasValue)
        {
            request.Offset = offset.Value;
        }
        if (limit.HasValue)
        {
            request.Limit = limit.Value;
        }

        return request;
    }

    /// <summary>
    /// Builds the boost proto message from the boost model
    /// </summary>
    /// <param name="boost">The boost</param>
    /// <returns>The boost proto message, or null when no boost is set</returns>
    private static V1.Boost? BuildBoost(Boost? boost)
    {
        // The public Boost API takes double for every weight/decay so callers need no `f` suffix;
        // the proto declares `optional float weight` / `optional float decay_value`, so this builder
        // is the single point that narrows to float. NumericDecay origin/scale/offset stay double.
        if (boost is null)
        {
            return null;
        }

        var result = new V1.Boost();
        foreach (var condition in boost.Conditions)
        {
            var grpcCondition = new V1.Boost.Types.Condition();
            if (condition.Filter is not null)
            {
                grpcCondition.Filter = condition.Filter.InternalFilter;
            }
            else if (condition.TimeDecay is not null)
            {
                var timeDecay = new V1.Boost.Types.TimeDecayFunction
                {
                    Property = condition.TimeDecay.Property,
                    Origin = condition.TimeDecay.Origin,
                    Scale = condition.TimeDecay.Scale,
                };
                if (condition.TimeDecay.Offset is not null)
                {
                    timeDecay.Offset = condition.TimeDecay.Offset;
                }
                if (condition.TimeDecay.DecayCurve.HasValue)
                {
                    timeDecay.Curve = MapDecayCurve(condition.TimeDecay.DecayCurve.Value);
                }
                SetIfNotNull(v => timeDecay.DecayValue = (float)v, condition.TimeDecay.DecayValue);
                grpcCondition.TimeDecay = timeDecay;
            }
            else if (condition.NumericDecay is not null)
            {
                var numericDecay = new V1.Boost.Types.NumericDecayFunction
                {
                    Property = condition.NumericDecay.Property,
                    Origin = condition.NumericDecay.Origin,
                    Scale = condition.NumericDecay.Scale,
                };
                SetIfNotNull(v => numericDecay.Offset = v, condition.NumericDecay.Offset);
                if (condition.NumericDecay.DecayCurve.HasValue)
                {
                    numericDecay.Curve = MapDecayCurve(condition.NumericDecay.DecayCurve.Value);
                }
                SetIfNotNull(
                    v => numericDecay.DecayValue = (float)v,
                    condition.NumericDecay.DecayValue
                );
                grpcCondition.NumericDecay = numericDecay;
            }
            else if (condition.PropertyValue is not null)
            {
                var propertyValue = new V1.Boost.Types.PropertyValueFunction
                {
                    Property = condition.PropertyValue.Property,
                };
                if (condition.PropertyValue.ValueModifier.HasValue)
                {
                    propertyValue.Modifier = condition.PropertyValue.ValueModifier.Value switch
                    {
                        Boost.Modifier.Log1P => V1.Boost.Types.PropertyValueModifier.Log1P,
                        Boost.Modifier.Sqrt => V1.Boost.Types.PropertyValueModifier.Sqrt,
                        _ => V1.Boost.Types.PropertyValueModifier.Unspecified,
                    };
                }
                grpcCondition.PropertyValue = propertyValue;
            }
            SetIfNotNull(v => grpcCondition.Weight = (float)v, condition.Weight);
            result.Conditions.Add(grpcCondition);
        }
        SetIfNotNull(v => result.Weight = (float)v, boost.Weight);
        SetIfNotNull(v => result.Depth = v, boost.Depth);
        return result;
    }

    /// <summary>
    /// Maps the decay curve using the specified value
    /// </summary>
    /// <param name="curve">The curve</param>
    /// <returns>The decay curve</returns>
    private static V1.Boost.Types.DecayCurve MapDecayCurve(Boost.Curve curve) =>
        curve switch
        {
            Boost.Curve.Exponential => V1.Boost.Types.DecayCurve.Exponential,
            Boost.Curve.Gaussian => V1.Boost.Types.DecayCurve.Gauss,
            Boost.Curve.Linear => V1.Boost.Types.DecayCurve.Linear,
            _ => V1.Boost.Types.DecayCurve.Unspecified,
        };

    /// <summary>
    /// Gets the generative provider using the specified provider
    /// </summary>
    /// <param name="provider">The provider</param>
    /// <exception cref="NotSupportedException">Unknown generative provider type: {provider.GetType().Name}</exception>
    /// <returns>The result</returns>
    private static V1.GenerativeProvider GetGenerativeProvider(GenerativeProvider provider)
    {
        var result = new V1.GenerativeProvider { ReturnMetadata = provider.ReturnMetadata };

        switch (provider)
        {
            case Models.Generative.Providers.Anthropic a:
                result.Anthropic = new V1.GenerativeAnthropic
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                    StopSequences =
                        a.StopSequences != null
                            ? new V1.TextArray { Values = { a.StopSequences } }
                            : null,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                };
                SetIfNotNull(v => result.Anthropic.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Anthropic.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Anthropic.TopK = v, a.TopK);
                SetIfNotNull(v => result.Anthropic.TopP = (float)v, a.TopP);
                break;
            case Models.Generative.Providers.Anyscale a:
                result.Anyscale = new V1.GenerativeAnyscale
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                };
                SetIfNotNull(v => result.Anyscale.Temperature = (float)v, a.Temperature);
                break;
            case Models.Generative.Providers.AWSBedrock a:
                result.Aws = new V1.GenerativeAWS
                {
                    Model = a.Model ?? string.Empty,
                    Service = "bedrock",
                    Region = a.Region ?? string.Empty,
                    Endpoint = a.Endpoint ?? string.Empty,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                    StopSequences =
                        a.StopSequences != null
                            ? new V1.TextArray { Values = { a.StopSequences } }
                            : null,
                };
                SetIfNotNull(v => result.Aws.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Aws.MaxTokens = v, a.MaxTokens);
                // TODO - add top_k & top_p here when added to server-side proto
                // Check the latest available version of `grpc/proto/v1/generative.proto` (see GenerativeAWS) in the server repo
                break;
            case Models.Generative.Providers.AWSSagemaker a:
                result.Aws = new V1.GenerativeAWS
                {
                    Service = "sagemaker",
                    Region = a.Region ?? string.Empty,
                    Endpoint = a.Endpoint ?? string.Empty,
                    TargetModel = a.TargetModel ?? string.Empty,
                    TargetVariant = a.TargetVariant ?? string.Empty,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                    StopSequences =
                        a.StopSequences != null
                            ? new V1.TextArray { Values = { a.StopSequences } }
                            : null,
                };
                SetIfNotNull(v => result.Aws.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Aws.MaxTokens = v, a.MaxTokens);
                // TODO - add top_k & top_p here when added to server-side proto
                // Check the latest available version of `grpc/proto/v1/generative.proto` (see GenerativeAWS) in the server repo
                break;
            case Models.Generative.Providers.Cohere a:
                result.Cohere = new V1.GenerativeCohere
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                    StopSequences =
                        a.StopSequences != null
                            ? new V1.TextArray { Values = { a.StopSequences } }
                            : null,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                };
                SetIfNotNull(v => result.Cohere.FrequencyPenalty = (float)v, a.FrequencyPenalty);
                SetIfNotNull(v => result.Cohere.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Cohere.K = v, a.K);
                SetIfNotNull(v => result.Cohere.P = (float)v, a.P);
                SetIfNotNull(v => result.Cohere.PresencePenalty = (float)v, a.PresencePenalty);
                SetIfNotNull(v => result.Cohere.Temperature = (float)v, a.Temperature);
                break;
            case Models.Generative.Providers.Dummy:
                result.Dummy = new V1.GenerativeDummy();
                break;
            case Models.Generative.Providers.Mistral a:
                result.Mistral = new V1.GenerativeMistral
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                };
                SetIfNotNull(v => result.Mistral.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Mistral.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Mistral.TopP = (float)v, a.TopP);
                break;
            case Models.Generative.Providers.Ollama a:
                result.Ollama = new V1.GenerativeOllama
                {
                    ApiEndpoint = a.ApiEndpoint ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                };
                SetIfNotNull(v => result.Ollama.Temperature = (float)v, a.Temperature);
                break;
            case Models.Generative.Providers.AzureOpenAI a:
                result.Openai = new V1.GenerativeOpenAI
                {
                    Model = a.Model ?? string.Empty,
                    Stop = a.Stop != null ? new V1.TextArray { Values = { a.Stop } } : null,
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    ApiVersion = a.ApiVersion ?? string.Empty,
                    ResourceName = a.ResourceName ?? string.Empty,
                    DeploymentId = a.DeploymentId ?? string.Empty,
                    IsAzure = true,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                };
                SetIfNotNull(v => result.Openai.FrequencyPenalty = (float)v, a.FrequencyPenalty);
                SetIfNotNull(v => result.Openai.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Openai.N = v, a.N);
                SetIfNotNull(v => result.Openai.PresencePenalty = (float)v, a.PresencePenalty);
                SetIfNotNull(v => result.Openai.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Openai.TopP = (float)v, a.TopP);
                break;
            case Models.Generative.Providers.OpenAI a:
                result.Openai = new V1.GenerativeOpenAI
                {
                    Model = a.Model ?? string.Empty,
                    Stop = a.Stop != null ? new V1.TextArray { Values = { a.Stop } } : null,
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    ApiVersion = a.ApiVersion ?? string.Empty,
                    ResourceName = a.ResourceName ?? string.Empty,
                    DeploymentId = a.DeploymentId ?? string.Empty,
                    IsAzure = false,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                    ReasoningEffort = a.ReasoningEffort.HasValue
                        ? (V1.GenerativeOpenAI.Types.ReasoningEffort)a.ReasoningEffort.Value
                        : V1.GenerativeOpenAI.Types.ReasoningEffort.Unspecified,
                    Verbosity = a.Verbosity.HasValue
                        ? (V1.GenerativeOpenAI.Types.Verbosity)a.Verbosity.Value
                        : V1.GenerativeOpenAI.Types.Verbosity.Unspecified,
                };
                SetIfNotNull(v => result.Openai.FrequencyPenalty = (float)v, a.FrequencyPenalty);
                SetIfNotNull(v => result.Openai.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Openai.N = v, a.N);
                SetIfNotNull(v => result.Openai.PresencePenalty = (float)v, a.PresencePenalty);
                SetIfNotNull(v => result.Openai.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Openai.TopP = (float)v, a.TopP);
                break;
            case Models.Generative.Providers.GoogleVertex a:
                result.Google = new V1.GenerativeGoogle
                {
                    Model = a.Model ?? string.Empty,
                    StopSequences =
                        a.StopSequences != null
                            ? new V1.TextArray { Values = { a.StopSequences } }
                            : null,
                    ApiEndpoint = a.ApiEndpoint ?? string.Empty,
                    ProjectId = a.ProjectId ?? string.Empty,
                    EndpointId = a.EndpointId ?? string.Empty,
                    Region = a.Region ?? string.Empty,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                };
                // 'location' has explicit presence, so only set it when the caller supplied one;
                // an explicit empty value would suppress the server-side default.
                if (!string.IsNullOrEmpty(a.Location))
                {
                    result.Google.Location = a.Location;
                }
                SetIfNotNull(v => result.Google.FrequencyPenalty = (float)v, a.FrequencyPenalty);
                SetIfNotNull(v => result.Google.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Google.PresencePenalty = (float)v, a.PresencePenalty);
                SetIfNotNull(v => result.Google.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Google.TopK = v, a.TopK);
                SetIfNotNull(v => result.Google.TopP = (float)v, a.TopP);
                break;
            case Models.Generative.Providers.GoogleGemini a:
                result.Google = new V1.GenerativeGoogle
                {
                    Model = a.Model ?? string.Empty,
                    StopSequences =
                        a.StopSequences != null
                            ? new V1.TextArray { Values = { a.StopSequences } }
                            : null,
                    ApiEndpoint = "generativelanguage.googleapis.com",
                    ProjectId = string.Empty,
                    EndpointId = string.Empty,
                    Region = string.Empty,
                    // Location (a Vertex AI region) is not applicable to the Gemini
                    // (generative-language) API, so it is deliberately left unset.
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                };
                SetIfNotNull(v => result.Google.FrequencyPenalty = (float)v, a.FrequencyPenalty);
                SetIfNotNull(v => result.Google.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Google.PresencePenalty = (float)v, a.PresencePenalty);
                SetIfNotNull(v => result.Google.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Google.TopK = v, a.TopK);
                SetIfNotNull(v => result.Google.TopP = (float)v, a.TopP);
                break;
            case Models.Generative.Providers.Databricks a:
                result.Databricks = new V1.GenerativeDatabricks
                {
                    Endpoint = a.Endpoint ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                    LogProbs = a.LogProbs ?? false,
                    Stop = a.Stop != null ? new V1.TextArray { Values = { a.Stop } } : null,
                };
                SetIfNotNull(
                    v => result.Databricks.FrequencyPenalty = (float)v,
                    a.FrequencyPenalty
                );
                SetIfNotNull(v => result.Databricks.TopLogProbs = v, a.TopLogProbs);
                SetIfNotNull(v => result.Databricks.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Databricks.N = v, a.N);
                SetIfNotNull(v => result.Databricks.PresencePenalty = (float)v, a.PresencePenalty);
                SetIfNotNull(v => result.Databricks.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Databricks.TopP = (float)v, a.TopP);
                break;
            case Models.Generative.Providers.Deepseek a:
                result.Deepseek = new V1.GenerativeDeepseek
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                    Stop = a.Stop != null ? new V1.TextArray { Values = { a.Stop } } : null,
                };
                SetIfNotNull(v => result.Deepseek.Temperature = v, a.Temperature);
                SetIfNotNull(v => result.Deepseek.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Deepseek.FrequencyPenalty = v, a.FrequencyPenalty);
                SetIfNotNull(v => result.Deepseek.PresencePenalty = v, a.PresencePenalty);
                SetIfNotNull(v => result.Deepseek.TopP = v, a.TopP);
                break;
            case Models.Generative.Providers.DigitalOcean a:
                result.Digitalocean = new V1.GenerativeDigitalOcean
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                    Stop = a.Stop != null ? new V1.TextArray { Values = { a.Stop } } : null,
                };
                SetIfNotNull(v => result.Digitalocean.Temperature = v, a.Temperature);
                SetIfNotNull(v => result.Digitalocean.TopP = v, a.TopP);
                SetIfNotNull(v => result.Digitalocean.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Digitalocean.FrequencyPenalty = v, a.FrequencyPenalty);
                SetIfNotNull(v => result.Digitalocean.PresencePenalty = v, a.PresencePenalty);
                break;
            case Models.Generative.Providers.Meta a:
                result.Meta = new V1.GenerativeMeta
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                    ReasoningEffort = a.ReasoningEffort.HasValue
                        ? (V1.GenerativeMeta.Types.ReasoningEffort)a.ReasoningEffort.Value
                        : V1.GenerativeMeta.Types.ReasoningEffort.Unspecified,
                };
                SetIfNotNull(v => result.Meta.Temperature = v, a.Temperature);
                SetIfNotNull(v => result.Meta.TopP = v, a.TopP);
                SetIfNotNull(v => result.Meta.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Meta.FrequencyPenalty = v, a.FrequencyPenalty);
                SetIfNotNull(v => result.Meta.PresencePenalty = v, a.PresencePenalty);
                break;
            case Models.Generative.Providers.FriendliAI a:
                result.Friendliai = new V1.GenerativeFriendliAI
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                };
                SetIfNotNull(v => result.Friendliai.MaxTokens = v, a.MaxTokens);
                SetIfNotNull(v => result.Friendliai.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Friendliai.N = v, a.N);
                SetIfNotNull(v => result.Friendliai.TopP = (float)v, a.TopP);
                break;
            case Models.Generative.Providers.Nvidia a:
                result.Nvidia = new V1.GenerativeNvidia
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                };
                SetIfNotNull(v => result.Nvidia.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Nvidia.TopP = (float)v, a.TopP);
                SetIfNotNull(v => result.Nvidia.MaxTokens = v, a.MaxTokens);
                break;
            case Models.Generative.Providers.XAI a:
                result.Xai = new V1.GenerativeXAI
                {
                    BaseUrl = a.BaseUrl ?? string.Empty,
                    Model = a.Model ?? string.Empty,
                    Images = a.Images != null ? new V1.TextArray { Values = { a.Images } } : null,
                    ImageProperties =
                        a.ImageProperties != null
                            ? new V1.TextArray { Values = { a.ImageProperties } }
                            : null,
                };
                SetIfNotNull(v => result.Xai.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Xai.TopP = (float)v, a.TopP);
                SetIfNotNull(v => result.Xai.MaxTokens = v, a.MaxTokens);
                break;
            case Models.Generative.Providers.ContextualAI a:
                result.Contextualai = new V1.GenerativeContextualAI
                {
                    Model = a.Model ?? string.Empty,
                    SystemPrompt = a.SystemPrompt ?? string.Empty,
                    Knowledge =
                        a.Knowledge != null ? new V1.TextArray { Values = { a.Knowledge } } : null,
                };
                SetIfNotNull(v => result.Contextualai.Temperature = (float)v, a.Temperature);
                SetIfNotNull(v => result.Contextualai.TopP = (float)v, a.TopP);
                SetIfNotNull(v => result.Contextualai.MaxNewTokens = v, a.MaxNewTokens);
                SetIfNotNull(v => result.Contextualai.AvoidCommentary = v, a.AvoidCommentary);
                break;
            default:
                throw new NotSupportedException(
                    $"Unknown generative provider type: {provider.GetType().Name}"
                );
        }

        return result;
    }

    /// <summary>
    /// Maps the consistency level using the specified value
    /// </summary>
    /// <param name="value">The value</param>
    /// <exception cref="NotSupportedException">Consistency level {value} is not supported.</exception>
    /// <returns>The consistency level</returns>
    private static V1.ConsistencyLevel MapConsistencyLevel(ConsistencyLevels value)
    {
        return value switch
        {
            ConsistencyLevels.Unspecified => V1.ConsistencyLevel.Unspecified,
            ConsistencyLevels.All => V1.ConsistencyLevel.All,
            ConsistencyLevels.One => V1.ConsistencyLevel.One,
            ConsistencyLevels.Quorum => V1.ConsistencyLevel.Quorum,
            _ => throw new NotSupportedException($"Consistency level {value} is not supported."),
        };
    }

    /// <summary>
    /// Converts a NamedVector to gRPC V1.Vectors format.
    /// </summary>
    private static V1.Vectors ConvertToGrpcVector(NamedVector namedVector)
    {
        return new V1.Vectors
        {
            Name = namedVector.Name,
            Type = namedVector.IsMultiVector
                ? V1.Vectors.Types.VectorType.MultiFp32
                : V1.Vectors.Types.VectorType.SingleFp32,
            VectorBytes = namedVector.ToByteString(),
        };
    }

    /// <summary>
    /// Builds the target vector using the specified target vector
    /// </summary>
    /// <param name="targetVector">The target vector</param>
    /// <param name="vector">The vector</param>
    /// <returns>A targets targets and list of v 1 vector for target vector for targets and i list v 1 vectors vectors</returns>
    internal static (
        V1.Targets? targets,
        IList<V1.VectorForTarget>? vectorForTargets,
        IList<V1.Vectors>? vectors
    ) BuildTargetVector(TargetVectors? targetVector, IEnumerable<NamedVector>? vector = null)
    {
        IList<V1.VectorForTarget>? vectorForTarget = null;
        IList<V1.Vectors>? vectors = null;

        vector ??= [];

        // If no target vector specified, create one from vector names
        targetVector ??= new SimpleTargetVectors([
            .. vector
                .Select(v => v.Name)
                .Where(tv => string.IsNullOrEmpty(tv) is false)
                .ToHashSet()
                .Order(),
        ]);

        if (targetVector.Count() == 1 && vector.Count() == 1)
        {
            // If only one target vector is specified, use Vectors
            // This also covers the case where no target vector is specified and only one vector is provided
            // In this case, we assume the single provided vector is the target
            vectors = [.. vector.Select(v => ConvertToGrpcVector(v)).OrderBy(v => v.Name)];

            return (targetVector, vectorForTarget, vectors);
        }

        var vectorUniqueNames = vector.Select(v => v.Name).ToHashSet();
        var vectorsByName = vector.GroupBy(v => v.Name).ToDictionary(g => g.Key, g => g.ToList());

        // Get weights if targetVector is WeightedTargetVectors
        Dictionary<string, List<double?>> vectorInstanceWeights;
        if (targetVector is WeightedTargetVectors weighted)
        {
            vectorInstanceWeights = weighted
                .GetTargetWithWeights()
                .GroupBy(v => v.name)
                .ToDictionary(g => g.Key, g => g.Select(w => (double?)w.weight).ToList());
        }
        else
        {
            // For SimpleTargetVectors, no weights
            vectorInstanceWeights = targetVector.Targets.ToDictionary(
                t => t,
                t => new List<double?> { null }
            );
        }

        // Determine if we should use VectorForTargets:
        // 1. Multiple distinct target names, OR
        // 2. Multiple vectors for the same target (e.g., Sum with same name)
        // 3. A combination method is specified (Sum, Average, Minimum, etc.)
        bool vectorNamesMatch = vectorUniqueNames.SetEquals(targetVector.Targets);
        bool vectorsMatchTargets = vectorsByName.Count == vectorInstanceWeights.Count;
        bool hasCombinationMethod = targetVector.Combination != V1.CombinationMethod.Unspecified;
        bool hasMultipleVectorsPerTarget = vectorsByName.Any(kvp => kvp.Value.Count > 1);
        bool weightsCheck = true;

        if (
            targetVector.Combination == V1.CombinationMethod.TypeManual
            || targetVector.Combination == V1.CombinationMethod.TypeRelativeScore
        )
        {
            // Ensure all vectors are present and match the weights provided
            bool allVectorsPresentAndMatchingWeights = vectorsByName.All(kv =>
                vectorInstanceWeights.TryGetValue(kv.Key, out var weights)
                && weights.Count == kv.Value.Count
            );
            bool vectorsUseWeights =
                vector.Count() == vectorInstanceWeights.Sum(kvp => kvp.Value.Count);

            weightsCheck = allVectorsPresentAndMatchingWeights && vectorsUseWeights;
        }

        // Use VectorForTargets when:
        // - Multiple distinct targets with matching vectors, OR
        // - Multiple vectors for the same target (e.g., Sum, or just multiple vectors with same name)
        bool useVectorForTargets =
            (targetVector.Count() > 1 && vectorNamesMatch && vectorsMatchTargets && weightsCheck)
            || (hasMultipleVectorsPerTarget && vectorNamesMatch);

        if (useVectorForTargets)
        {
            vectorForTarget =
            [
                .. vectorUniqueNames
                    .Select(name => new V1.VectorForTarget()
                    {
                        Name = name,
                        Vectors = { vectorsByName[name].Select(v => ConvertToGrpcVector(v)) },
                    })
                    .OrderBy(vft => vft.Name),
            ];

            return (targetVector, vectorForTarget, vectors);
        }

        vectors = [.. vector.Select(v => ConvertToGrpcVector(v))];

        return (targetVector, vectorForTarget, vectors);
    }

    /// <summary>
    /// Overload for VectorSearchInput which contains both vectors and target configuration.
    /// </summary>
    internal static (
        V1.Targets? targets,
        IList<V1.VectorForTarget>? vectorForTargets,
        IList<V1.Vectors>? vectors
    ) BuildTargetVector(VectorSearchInput? vectorSearchInput)
    {
        if (vectorSearchInput == null)
            return (null, null, null);

        var namedVectors = vectorSearchInput.ToList();

        // Create TargetVectors from VectorSearchInput configuration
        TargetVectors targetVector;
        if (vectorSearchInput.Weights != null && vectorSearchInput.Weights.Count > 0)
        {
            // Weighted targets
            targetVector = new WeightedTargetVectors(
                vectorSearchInput.Targets ?? [.. vectorSearchInput.Vectors.Keys],
                vectorSearchInput.Combination,
                vectorSearchInput.Weights
            );
        }
        else if (vectorSearchInput.Targets != null)
        {
            // Simple targets with combination method
            targetVector = new SimpleTargetVectors(
                vectorSearchInput.Targets,
                vectorSearchInput.Combination
            );
        }
        else
        {
            // Default: use vector names as targets
            targetVector = new SimpleTargetVectors(
                [.. vectorSearchInput.Vectors.Keys],
                vectorSearchInput.Combination
            );
        }

        // Reuse the existing BuildTargetVector logic
        return BuildTargetVector(targetVector, namedVectors);
    }

    /// <summary>
    /// Builds the near text using the specified query
    /// </summary>
    /// <param name="query">The query</param>
    /// <param name="distance">The distance</param>
    /// <param name="certainty">The certainty</param>
    /// <param name="moveTo">The move to</param>
    /// <param name="moveAway">The move away</param>
    /// <param name="targetVector">The target vector</param>
    /// <param name="diversitySelection">The diversity selection</param>
    /// <returns>The near text</returns>
    private static V1.NearTextSearch BuildNearText(
        string[] query,
        double? distance,
        double? certainty,
        Move? moveTo,
        Move? moveAway,
        TargetVectors? targetVector = null,
        Diversity? diversitySelection = null
    )
    {
        var nearText = new V1.NearTextSearch
        {
            Query = { query },
            Targets = targetVector ?? new V1.Targets(),
        };

        if (moveTo is not null)
        {
            var uuids = moveTo.Objects is null ? [] : moveTo.Objects.Select(x => x.ToString());
            var concepts = moveTo.Concepts is null ? [] : moveTo.Concepts;
            nearText.MoveTo = new V1.NearTextSearch.Types.Move
            {
                Uuids = { uuids },
                Concepts = { concepts },
                Force = moveTo.Force,
            };
        }

        if (moveAway is not null)
        {
            var uuids = moveAway.Objects is null ? [] : moveAway.Objects.Select(x => x.ToString());
            var concepts = moveAway.Concepts is null ? [] : moveAway.Concepts;
            nearText.MoveAway = new V1.NearTextSearch.Types.Move
            {
                Uuids = { uuids },
                Concepts = { concepts },
                Force = moveAway.Force,
            };
        }

        if (distance is not null)
        {
            nearText.Distance = distance.Value;
        }

        if (certainty.HasValue)
        {
            nearText.Certainty = certainty.Value;
        }

        var selection = BuildSelection(diversitySelection);
        if (selection is not null)
        {
            nearText.Selection = selection;
        }

        return nearText;
    }

    /// <summary>
    /// Builds the near vector using the specified vectors
    /// </summary>
    /// <param name="vectors">The vectors</param>
    /// <param name="certainty">The certainty</param>
    /// <param name="distance">The distance</param>
    /// <param name="diversitySelection">The diversity selection</param>
    /// <returns>The near vector</returns>
    private static V1.NearVector BuildNearVector(
        VectorSearchInput vectors,
        double? certainty,
        double? distance,
        Diversity? diversitySelection = null
    )
    {
        V1.NearVector nearVector = new();

        if (distance.HasValue)
        {
            nearVector.Distance = distance.Value;
        }

        if (certainty.HasValue)
        {
            nearVector.Certainty = certainty.Value;
        }

        var (targets, vectorForTarget, vectorsLocal) = BuildTargetVector(vectors);

        if (targets is not null)
        {
            nearVector.Targets = targets;
        }
        if (vectorForTarget is not null)
        {
            nearVector.VectorForTargets.Add(vectorForTarget);
        }
        else if (vectorsLocal is not null)
        {
            nearVector.Vectors.Add(vectorsLocal);
        }

        var selection = BuildSelection(diversitySelection);
        if (selection is not null)
        {
            nearVector.Selection = selection;
        }

        return nearVector;
    }

    /// <summary>
    /// The minimum server version per release branch that supports cross-property BM25 AND;
    /// the feature landed in 1.39.0 and was backported to the 1.37 and 1.38 branches.
    /// </summary>
    private static readonly Version[] AndCrossMinimumVersions =
    [
        new(1, 37, 15),
        new(1, 38, 8),
        new(1, 39, 0),
    ];

    /// <summary>
    /// Throws when the operator is <see cref="BM25Operator.AndCross"/> and the connected server
    /// predates it. Pre-backport servers do not reject the unknown operator — they silently fall
    /// back to 'Or' semantics. Does nothing when the server version is unknown.
    /// </summary>
    /// <param name="searchOperator">The search operator</param>
    /// <exception cref="WeaviateVersionMismatchException">The server does not support the operator.</exception>
    private void EnsureBM25OperatorSupported(BM25Operator? searchOperator)
    {
        if (searchOperator is not BM25Operator.AndCross || _serverVersion is null)
        {
            return;
        }

        foreach (var minimum in AndCrossMinimumVersions)
        {
            if (_serverVersion.Major == minimum.Major && _serverVersion.Minor == minimum.Minor)
            {
                if (_serverVersion >= minimum)
                {
                    return;
                }
                break;
            }
        }
        if (_serverVersion >= AndCrossMinimumVersions[^1])
        {
            return;
        }

        throw new WeaviateVersionMismatchException(
            $"BM25Operator.AndCross (backported to {string.Join<Version>(" and ", AndCrossMinimumVersions[..^1])})",
            AndCrossMinimumVersions[^1],
            _serverVersion
        );
    }

    /// <summary>
    /// Builds the bm 25 using the specified request
    /// </summary>
    /// <param name="request">The request</param>
    /// <param name="query">The query</param>
    /// <param name="properties">The properties</param>
    /// <param name="searchOperator">The search operator</param>
    private void BuildBM25(
        V1.SearchRequest request,
        string query,
        string[]? properties = null,
        BM25Operator? searchOperator = null
    )
    {
        request.Bm25Search = new V1.BM25() { Query = query };

        if (properties is not null)
        {
            request.Bm25Search.Properties.AddRange(properties);
        }
        if (searchOperator != null)
        {
            EnsureBM25OperatorSupported(searchOperator);
            request.Bm25Search.SearchOperator = new()
            {
                Operator = searchOperator switch
                {
                    BM25Operator.And => V1.SearchOperatorOptions.Types.Operator.And,
                    BM25Operator.AndCross => V1.SearchOperatorOptions.Types.Operator.AndCross,
                    BM25Operator.Or => V1.SearchOperatorOptions.Types.Operator.Or,
                    _ => V1.SearchOperatorOptions.Types.Operator.Unspecified,
                },
                MinimumOrTokensMatch = (searchOperator as BM25Operator.Or)?.MinimumMatch ?? 1,
            };
        }
    }

    /// <summary>
    /// Builds the hybrid using the specified query
    /// </summary>
    /// <param name="query">The query</param>
    /// <param name="alpha">The alpha value</param>
    /// <param name="vectors">The vectors</param>
    /// <param name="queryProperties">The query properties</param>
    /// <param name="fusionType">The fusion type</param>
    /// <param name="maxVectorDistance">The max vector distance</param>
    /// <param name="bm25Operator">The bm 25 operator</param>
    /// <param name="diversitySelection">The diversity selection</param>
    /// <returns>The hybrid</returns>
    private V1.Hybrid BuildHybrid(
        string? query = null,
        float? alpha = null,
        HybridVectorInput? vectors = null,
        string[]? queryProperties = null,
        HybridFusion? fusionType = null,
        float? maxVectorDistance = null,
        BM25Operator? bm25Operator = null,
        Diversity? diversitySelection = null
    )
    {
        var hybrid = new V1.Hybrid();

        // Handle query field
        if (!string.IsNullOrEmpty(query))
        {
            hybrid.Query = query;
        }
        else
        {
            // Set empty query for pure vector search (required for Weaviate 1.36+)
            hybrid.Query = string.Empty;
        }

        // Set alpha in the appropriate field based on server version
        if (this._useAlphaParam) // Weaviate >= 1.36: use new AlphaParam field
        {
            hybrid.UseAlphaParam = true;

            // For pure vector search (no query), set alpha=1.0 explicitly
            // For hybrid search (with query), only set AlphaParam if explicitly provided
            if (string.IsNullOrEmpty(query) && !alpha.HasValue)
            {
                hybrid.AlphaParam = 1.0f;
            }
            else if (alpha.HasValue)
            {
                hybrid.AlphaParam = alpha.Value;
            }
        }
        else // Weaviate < 1.36: use deprecated Alpha field with defaults
        {
#pragma warning disable CS0612 // Type or member is obsolete
            // Pure vector search (no query): default to alpha=1.0
            // Hybrid search (with query): default to alpha=0.7
            if (string.IsNullOrEmpty(query) && !alpha.HasValue)
            {
                hybrid.Alpha = 1.0f;
            }
            else
            {
                hybrid.Alpha = alpha ?? 0.7f;
            }
#pragma warning restore CS0612 // Type or member is obsolete
        }

        // Pattern match on HybridVectorInput to build the appropriate search type
        if (vectors != null)
        {
            vectors.Match<object?>(
                onVectorSearch: vectorSearchInput =>
                {
                    // Build target vectors from VectorSearchInput (includes combination method)
                    var (targets, vfts, vectorsGrpc) = BuildTargetVector(vectorSearchInput);
                    // Set targets for hybrid search
                    if (targets is not null)
                    {
                        hybrid.Targets = targets;
                    }
                    // For Hybrid, vectors go in Vectors field (not VectorForTargets)
                    // If VectorForTargets was computed, flatten them into Vectors
                    if (vfts is not null)
                    {
                        foreach (var vft in vfts)
                        {
                            hybrid.Vectors.Add(vft.Vectors);
                        }
                    }
                    else if (vectorsGrpc is not null)
                    {
                        hybrid.Vectors.Add(vectorsGrpc);
                    }
                    return null;
                },
                onNearText: nearText =>
                {
                    hybrid.NearText = BuildNearText(
                        nearText.Query.ToArray(),
                        nearText.Distance,
                        nearText.Certainty,
                        nearText.MoveTo,
                        nearText.MoveAway,
                        nearText.TargetVectors
                    );
                    // Move targets to Hybrid message (matching Python client behavior)
                    hybrid.Targets = hybrid.NearText.Targets;
                    hybrid.NearText.Targets = new V1.Targets();
                    return null;
                },
                onNearVector: nearVector =>
                {
                    hybrid.NearVector = BuildNearVector(
                        nearVector.Vector,
                        nearVector.Certainty,
                        nearVector.Distance
                    );
                    // Move targets to Hybrid message (matching Python client behavior)
                    hybrid.Targets = hybrid.NearVector.Targets;
                    hybrid.NearVector.Targets = new V1.Targets();
                    return null;
                }
            );
        }

        if (queryProperties is not null)
        {
            hybrid.Properties.AddRange(queryProperties);
        }
        if (fusionType.HasValue)
        {
            hybrid.FusionType = fusionType switch
            {
                HybridFusion.Ranked => V1.Hybrid.Types.FusionType.Ranked,
                HybridFusion.RelativeScore => V1.Hybrid.Types.FusionType.RelativeScore,
                _ => V1.Hybrid.Types.FusionType.Unspecified,
            };
        }
        if (maxVectorDistance.HasValue)
        {
            hybrid.VectorDistance = maxVectorDistance.Value;
        }
        if (bm25Operator != null)
        {
            EnsureBM25OperatorSupported(bm25Operator);
            hybrid.Bm25SearchOperator = new()
            {
                Operator = bm25Operator switch
                {
                    BM25Operator.And => V1.SearchOperatorOptions.Types.Operator.And,
                    BM25Operator.AndCross => V1.SearchOperatorOptions.Types.Operator.AndCross,
                    BM25Operator.Or => V1.SearchOperatorOptions.Types.Operator.Or,
                    _ => V1.SearchOperatorOptions.Types.Operator.Unspecified,
                },
                MinimumOrTokensMatch = (bm25Operator as BM25Operator.Or)?.MinimumMatch ?? 1,
            };
        }
        var selection = BuildSelection(diversitySelection);
        if (selection is not null)
        {
            hybrid.Selection = selection;
        }

        return hybrid;
    }

    /// <summary>
    /// Builds the selection using the specified diversity selection
    /// </summary>
    /// <param name="diversitySelection">The diversity selection</param>
    /// <returns>The selection, or null when no diversity selection was requested</returns>
    private static V1.Selection? BuildSelection(Diversity? diversitySelection)
    {
        if (diversitySelection is not Diversity.MMR mmr)
        {
            return null;
        }

        var mmrGrpc = new V1.Selection.Types.MMR();
        if (mmr.Limit.HasValue)
        {
            mmrGrpc.Limit = mmr.Limit.Value;
        }
        if (mmr.Balance.HasValue)
        {
            mmrGrpc.Balance = mmr.Balance.Value;
        }
        if (mmr.MinDistance.HasValue)
        {
            mmrGrpc.MinDistance = mmr.MinDistance.Value;
        }

        return new V1.Selection { Mmr = mmrGrpc };
    }

    /// <summary>
    /// Builds the near object using the specified object id
    /// </summary>
    /// <param name="objectID">The object id</param>
    /// <param name="certainty">The certainty</param>
    /// <param name="distance">The distance</param>
    /// <param name="targetVector">The target vector</param>
    /// <param name="diversitySelection">The diversity selection</param>
    /// <returns>The near object</returns>
    private static V1.NearObject BuildNearObject(
        Guid objectID,
        double? certainty,
        double? distance,
        TargetVectors? targetVector,
        Diversity? diversitySelection = null
    )
    {
        var nearObject = new V1.NearObject { Id = objectID.ToString() };

        if (certainty.HasValue)
        {
            nearObject.Certainty = certainty.Value;
        }

        if (distance.HasValue)
        {
            nearObject.Distance = distance.Value;
        }

        nearObject.Targets = targetVector ?? new V1.Targets();

        var selection = BuildSelection(diversitySelection);
        if (selection is not null)
        {
            nearObject.Selection = selection;
        }

        return nearObject;
    }
}
