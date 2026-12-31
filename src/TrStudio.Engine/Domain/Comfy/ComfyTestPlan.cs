using System.Globalization;
using System.Text.Json.Nodes;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// What a test of a workflow sends: the controls the Operator matched (as specs that name the graph input each fills), the values
/// they carry (each control's default) and the seed. One plan feeds both the "Exact JSON sent" view and the real test run, so the
/// JSON shown is the JSON posted.
/// </summary>
/// <param name="Specs">The matched controls, each naming its graph input.</param>
/// <param name="ParamsJson">The values by control key (the defaults; a seed when the default is blank or negative).</param>
/// <param name="Seed">The seed in use.</param>
public sealed record ComfyTestPlan(IReadOnlyList<ModelParamSpec> Specs, string ParamsJson, long Seed)
{
    /// <summary>The client id the test posts under.</summary>
    public const string ClientId = "trstudio-test";

    /// <summary>The file name shown for the test picture in the JSON before it is uploaded (ComfyUI gives the real name on upload).</summary>
    public const string TestPictureName = "trstudio-test-picture.png";

    /// <summary>The picture specs of the plan: type <c>image</c> with a graph input.</summary>
    public IReadOnlyList<ModelParamSpec> PictureSpecs => ComfyParamApplier.PictureSpecs(Specs);

    /// <summary>Builds the plan.</summary>
    /// <param name="aMapper">The mapper that turns matched inputs into specs.</param>
    /// <param name="aWorkflowJson">The API-format graph.</param>
    /// <param name="aMappings">The matched inputs (only the ones in use).</param>
    /// <param name="aSeed">The seed to use, or null to pick one.</param>
    /// <param name="aExtraParamsJson">Extra values by control key or <c>{node}.{input}</c>, or null.</param>
    /// <param name="aPictureAssetId">The picture asset to give every picture control, or null.</param>
    /// <returns>The plan.</returns>
    public static ComfyTestPlan Create(ComfyParamMapper aMapper, string aWorkflowJson, IReadOnlyList<ComfyParamMapping> aMappings, long? aSeed, string? aExtraParamsJson, Guid? aPictureAssetId = null)
    {
        var vSpecs = aMapper.MapParams(aWorkflowJson, aMappings);
        var vSeed = aSeed ?? Random.Shared.NextInt64(1, 1L << 40);
        var vParams = ComfyParamApplier.ParseParams(aExtraParamsJson);
        foreach (var vSpec in vSpecs)
        {
            if (vSpec.Type == "image")
            {
                if (aPictureAssetId is { } vPicture)
                {
                    vParams[vSpec.Key] = vPicture.ToString();
                }

                continue;
            }

            if (vSpec.Key == "seed")
            {
                var vGiven = long.TryParse(vSpec.DefaultValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var vFromDefault) && vFromDefault >= 0;
                vParams["seed"] = vGiven ? vFromDefault : vSeed;
                continue;
            }

            if (!string.IsNullOrEmpty(vSpec.DefaultValue) && vParams[vSpec.Key] is null)
            {
                vParams[vSpec.Key] = vSpec.DefaultValue;
            }
        }

        return new ComfyTestPlan(vSpecs, vParams.ToJsonString(), vParams["seed"] is { } vNode && long.TryParse(vNode.ToString(), out var vUsed) ? vUsed : vSeed);
    }
}
