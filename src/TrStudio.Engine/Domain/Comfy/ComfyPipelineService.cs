using System.Text.Json;
using Microsoft.Extensions.Logging;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// Default <see cref="IComfyPipelineService"/> orchestrating the ComfyUI pipeline
/// (FN-043..050/BRD-34..41): parse, map, dependency-scan and debug are delegated to the pure
/// domain components; save-as-model, versioning/pin and the sandbox-smoke go-live gate persist
/// through the workflow and registry repositories. The workflow graph lives only in
/// <c>ComfyWorkflowVersion</c> rows — the creator-facing registry read never exposes it.
/// </summary>
public class ComfyPipelineService : IComfyPipelineService
{
    /// <summary>The provider-kind name recorded on ComfyUI-backed registry rows and used for the graph-store key.</summary>
    public const string ComfyProviderName = "ComfyUi";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly ComfyWorkflowParser objParser;
    private readonly ComfyParamMapper objMapper;
    private readonly ComfyDependencyScanner objScanner;
    private readonly ComfyGraphBuilder objGraphBuilder;
    private readonly IComfyWorkflowRepository objWorkflowRepository;
    private readonly IRegistryRepository objRegistryRepository;
    private readonly ComfyUiOptions objOptions;
    private readonly ILogger<ComfyPipelineService> objLogger;
    private readonly IHttpClientFactory? objHttpClientFactory;
    private readonly ComfyApiClient? objApiClient;
    private readonly ComfyWorkflowConverter objConverter;
    private readonly ComfyTestRunService? objTestRuns;
    private ComfyInventory? objInventoryCache;
    private DateTime objInventoryReadUtc = DateTime.MinValue;
    private string? objInventoryBaseUrl;
    private ComfyNodeCatalog? objCatalogCache;
    private string? objCatalogBaseUrl;
    private DateTime objCatalogReadUtc = DateTime.MinValue;

    /// <summary>The named HTTP client used to ask ComfyUI what it holds (REQ-FN-047).</summary>
    public const string InventoryHttpClientName = "ComfyUI";

    /// <summary>
    /// Initialises the pipeline service.
    /// </summary>
    /// <param name="aParser">The workflow parser (FN-043).</param>
    /// <param name="aMapper">The input-to-param mapper (FN-044).</param>
    /// <param name="aScanner">The dependency scanner (FN-047).</param>
    /// <param name="aGraphBuilder">The submitted-JSON builder (FN-046).</param>
    /// <param name="aWorkflowRepository">The workflow + version data access.</param>
    /// <param name="aRegistryRepository">The model registry data access.</param>
    /// <param name="aOptions">The ComfyUI options (base URL + sandbox fallback).</param>
    /// <param name="aLogger">Structured logger.</param>
    /// <param name="aHttpClientFactory">Factory of the HTTP client that asks ComfyUI what it holds.</param>
    /// <param name="aApiClient">The ComfyUI REST client (built from the factory when null).</param>
    /// <param name="aConverter">The UI-format to API-format converter.</param>
    /// <param name="aTestRuns">The real test runs; a saved version is marked tested when it names a run that succeeded.</param>
    public ComfyPipelineService(
        ComfyWorkflowParser aParser,
        ComfyParamMapper aMapper,
        ComfyDependencyScanner aScanner,
        ComfyGraphBuilder aGraphBuilder,
        IComfyWorkflowRepository aWorkflowRepository,
        IRegistryRepository aRegistryRepository,
        ComfyUiOptions aOptions,
        ILogger<ComfyPipelineService> aLogger,
        IHttpClientFactory? aHttpClientFactory = null,
        ComfyApiClient? aApiClient = null,
        ComfyWorkflowConverter? aConverter = null,
        ComfyTestRunService? aTestRuns = null)
    {
        objTestRuns = aTestRuns;
        objHttpClientFactory = aHttpClientFactory;
        objApiClient = aApiClient ?? (aHttpClientFactory is null ? null : new ComfyApiClient(aHttpClientFactory, aOptions));
        objConverter = aConverter ?? new ComfyWorkflowConverter();
        objParser = aParser;
        objMapper = aMapper;
        objScanner = aScanner;
        objGraphBuilder = aGraphBuilder;
        objWorkflowRepository = aWorkflowRepository;
        objRegistryRepository = aRegistryRepository;
        objOptions = aOptions;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public ComfyImportResult Parse(string aWorkflowJson) => objParser.Parse(aWorkflowJson);

    /// <inheritdoc />
    public IReadOnlyList<ModelParamSpec> MapParams(string aWorkflowJson, IReadOnlyList<ComfyParamMapping> aMappings)
        => objMapper.MapParams(aWorkflowJson, aMappings);

    /// <inheritdoc />
    public ComfyDependencyReport ScanDependencies(string aWorkflowJson) => objScanner.Scan(aWorkflowJson);

    /// <inheritdoc />
    public async Task<ComfyDependencyReport> ScanDependenciesAsync(string aWorkflowJson, CancellationToken aCancellationToken = default)
    {
        var vInventory = await ReadInventoryAsync(aCancellationToken).ConfigureAwait(false);
        var vReport = objScanner.Scan(aWorkflowJson, vInventory);
        vReport.CheckedWithComfyUi = vInventory is not null;
        return vReport;
    }

    /// <summary>Asks the configured ComfyUI for <c>/object_info</c>; null when not set up or not reachable.</summary>
    private async Task<ComfyInventory?> ReadInventoryAsync(CancellationToken aCancellationToken)
    {
        if (!objOptions.IsConfigured || objHttpClientFactory is null)
        {
            return null;
        }

        // The same address is asked again within seconds while the screen is used; keep the answer for half a minute,
        // for that address only: connecting another ComfyUI (Hardware and Setup changes the address) asks the new one at once.
        var vBaseUrl = objOptions.BaseUrl.TrimEnd('/');
        if (objInventoryCache is not null && string.Equals(objInventoryBaseUrl, vBaseUrl, StringComparison.OrdinalIgnoreCase) && DateTime.UtcNow - objInventoryReadUtc < TimeSpan.FromSeconds(30))
        {
            return objInventoryCache;
        }

        try
        {
            var vClient = objHttpClientFactory.CreateClient(InventoryHttpClientName);
            using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vTimeout.CancelAfter(TimeSpan.FromSeconds(15));
            var vJson = await vClient.GetStringAsync($"{objOptions.BaseUrl.TrimEnd('/')}/object_info", vTimeout.Token).ConfigureAwait(false);
            objInventoryCache = ComfyInventory.Parse(vJson);
            objInventoryBaseUrl = vBaseUrl;
            objInventoryReadUtc = DateTime.UtcNow;
            return objInventoryCache;
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or JsonException)
        {
            objLogger.LogWarning("ComfyUI at {BaseUrl} could not be asked what it holds: {Message}", objOptions.BaseUrl, vException.Message);
            return null;
        }
    }

    /// <inheritdoc />
    public ComfyDebugData BuildDebug(string aWorkflowJson, string? aParamsJson)
    {
        var vParsed = objParser.Parse(aWorkflowJson);
        var vDebug = new ComfyDebugData
        {
            SubmittedJson = objGraphBuilder.BuildSubmittedJson(aWorkflowJson, aParamsJson),
            Dependencies = objScanner.Scan(aWorkflowJson),
            Degraded = !objOptions.IsConfigured
        };

        vDebug.Message = objOptions.IsConfigured
            ? "Debug bundle built. Submit to ComfyUI to populate live per-node status over the WebSocket."
            : ComfyUiOptions.NotConfiguredMessage;

        // Pre-run per-node status is 'pending' for every node; a live run fills these from the
        // ComfyUI WebSocket (execution + execution_error messages).
        if (vParsed.Ok)
        {
            vDebug.NodeStatuses = vParsed.Nodes
                .Select(aNode => new ComfyNodeStatus { NodeId = aNode.NodeId, ClassType = aNode.ClassType, Status = "pending" })
                .ToList();
        }

        return vDebug;
    }

    /// <inheritdoc />
    public async Task<ComfyDebugData> BuildDebugAsync(ComfyDebugRequest aRequest, CancellationToken aCancellationToken = default)
    {
        var vParsed = objParser.Parse(aRequest.WorkflowJson);
        var vInventory = await ReadInventoryAsync(aCancellationToken).ConfigureAwait(false);
        var vReport = objScanner.Scan(aRequest.WorkflowJson, vInventory);
        vReport.CheckedWithComfyUi = vInventory is not null;

        // The exact request the provider would send: the real graph with the matched values (and the seed) filled in.
        var vPlan = ComfyTestPlan.Create(objMapper, aRequest.WorkflowJson, aRequest.Mappings, aRequest.Seed, aRequest.ParamsJson);
        string vSubmitted;
        try
        {
            var vPictureNames = vPlan.Specs.Where(aSpec => aSpec.Type == "image" && !string.IsNullOrWhiteSpace(aSpec.NodeInput))
                .ToDictionary(aSpec => aSpec.Key, _ => ComfyTestPlan.TestPictureName, StringComparer.Ordinal);
            var vGraph = ComfyParamApplier.BuildGraph(objGraphBuilder, aRequest.WorkflowJson, vPlan.Specs, vPlan.ParamsJson, vPictureNames, vPlan.Seed);
            vSubmitted = new System.Text.Json.Nodes.JsonObject { ["prompt"] = vGraph, ["client_id"] = ComfyTestPlan.ClientId }
                .ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception vException) when (vException is InvalidOperationException or JsonException)
        {
            vSubmitted = objGraphBuilder.BuildSubmittedJson(aRequest.WorkflowJson, aRequest.ParamsJson);
        }

        var vDebug = new ComfyDebugData { SubmittedJson = vSubmitted, Dependencies = vReport, Degraded = !objOptions.IsConfigured };
        vDebug.Message = !objOptions.IsConfigured
            ? ComfyUiOptions.NotConfiguredMessage
            : vInventory is null
                ? "ComfyUI is set up but did not answer, so the nodes were judged from a built-in list. Check that it runs, then press Run."
                : $"Checked against this ComfyUI ({vInventory.NodeCount} node types). Press Run to send it for real.";

        if (vParsed.Ok)
        {
            var vMissingNodes = vReport.MissingCustomNodes.Select(aDep => aDep.Name).ToHashSet(StringComparer.Ordinal);
            var vMissingFiles = vReport.MissingModelFiles.Select(aDep => aDep.Name).ToHashSet(StringComparer.Ordinal);
            vDebug.NodeStatuses = vParsed.Nodes.Select(aNode =>
            {
                var vStatus = new ComfyNodeStatus { NodeId = aNode.NodeId, ClassType = aNode.ClassType, Status = "pending" };
                if (vMissingNodes.Contains(aNode.ClassType))
                {
                    vStatus.Status = "error";
                    vStatus.Error = "missing node";
                }
                else if (aNode.Inputs.FirstOrDefault(aInput => aInput.Kind == "scalar" && ComfyBuiltinNodes.IsModelFileInput(aInput.Name)
                             && !string.IsNullOrWhiteSpace(aInput.Value) && vMissingFiles.Contains(aInput.Value!)) is { } vFile)
                {
                    vStatus.Status = "error";
                    vStatus.Error = $"model file not in ComfyUI: {vFile.Value}";
                }

                return vStatus;
            }).ToList();
        }

        return vDebug;
    }

    /// <inheritdoc />
    public async Task<RegistryModel> SaveAsModelAsync(ComfySaveAsModelRequest aRequest, string aOwnerUserId, CancellationToken aCancellationToken = default)
    {
        if (aRequest is null)
        {
            throw new ArgumentNullException(nameof(aRequest));
        }

        if (string.IsNullOrWhiteSpace(aRequest.ModelId))
        {
            throw new ArgumentException("A model id is required.", nameof(aRequest));
        }

        var vParsed = objParser.Parse(aRequest.WorkflowJson);
        if (!vParsed.Ok)
        {
            throw new ArgumentException(vParsed.Error ?? "The workflow JSON could not be parsed.", nameof(aRequest));
        }

        // What the model is for sets its task and, when the Operator named no controls, suggests the standard ones.
        var vTask = ComfyPurpose.TaskFor(aRequest.Purpose) is { } vPurposeTask && aRequest.Task == GenerationTaskType.WorkflowRun ? vPurposeTask : aRequest.Task;
        var vMappings = aRequest.Mappings.Count > 0 ? aRequest.Mappings : ComfyPurpose.Suggest(aRequest.WorkflowJson, aRequest.Purpose);
        var vParams = objMapper.MapParams(aRequest.WorkflowJson, vMappings).ToList();

        // 1) Persist the imported workflow and its first version (the graph lives here, hidden from creators).
        var vNow = DateTime.UtcNow;
        var vWorkflow = new ComfyWorkflow
        {
            WorkflowId = Guid.NewGuid(),
            OwnerUserId = aOwnerUserId,
            Name = string.IsNullOrWhiteSpace(aRequest.WorkflowName) ? aRequest.DisplayName : aRequest.WorkflowName!,
            CreatedUtc = vNow,
            UpdatedUtc = vNow
        };
        await objWorkflowRepository.InsertWorkflowAsync(vWorkflow, aCancellationToken).ConfigureAwait(false);

        var vVersion = new ComfyWorkflowVersion
        {
            VersionId = Guid.NewGuid(),
            WorkflowId = vWorkflow.WorkflowId,
            VersionNumber = 1,
            GraphJson = aRequest.WorkflowJson,
            MappedParamsJson = JsonSerializer.Serialize(vParams, JsonOptions), // keeps NodeInput: the engine needs it to fill the graph
            SmokeStatus = "None",
            CreatedUtc = vNow
        };
        await objWorkflowRepository.InsertVersionAsync(vVersion, aCancellationToken).ConfigureAwait(false);

        // A real test run of this same graph that succeeded marks the version tested (the sandbox smoke the go-live gate asks for).
        var vTested = aRequest.TestRunId is { } vRunId && objTestRuns?.Succeeded(vRunId, aOwnerUserId, aRequest.WorkflowJson) == true;
        if (vTested)
        {
            await objWorkflowRepository.UpdateSmokeStatusAsync(vVersion.VersionId, "Passed", "Tested with a real run on ComfyUI before saving.", aCancellationToken).ConfigureAwait(false);
        }

        // 2) Create the registry row: ComfyUi provider, mapped params, pinned to version 1.
        //    IsReady is true only when a real test run passed (the go-live gate, FN-050); otherwise false.
        var vModel = new RegistryModel
        {
            Id = aRequest.ModelId,
            DisplayName = string.IsNullOrWhiteSpace(aRequest.DisplayName) ? aRequest.ModelId : aRequest.DisplayName,
            Task = vTask,
            ProviderKind = ProviderKind.ComfyUi,
            Tier = aRequest.Tier,
            WorkflowRef = vVersion.VersionId.ToString(),
            // Creators read the registry row: it carries the controls, never the workflow inputs behind them.
            Params = vParams.Select(aParam => new ModelParamSpec
            {
                Key = aParam.Key, Type = aParam.Type, Required = aParam.Required, DefaultValue = aParam.DefaultValue,
                Values = aParam.Values, Min = aParam.Min, Max = aParam.Max, Label = aParam.Label
            }).ToList(),
            Languages = Array.Empty<string>(),
            License = aRequest.License,
            SafetyClass = aRequest.SafetyClass,
            // A version tested by a real run on ComfyUI goes live at once: the screen has no separate go-live step, so an
            // untested-only gate left every saved Local model unusable (first real run, 2 Dec 2026).
            IsReady = vTested,
            IsEnabled = aRequest.IsEnabled
        };
        await objRegistryRepository.UpsertAsync(vModel, aCancellationToken).ConfigureAwait(false);

        objLogger.LogInformation(
            "Saved ComfyUI workflow {WorkflowId} v1 as registry model {ModelId} ({ParamCount} params, graph hidden)",
            vWorkflow.WorkflowId, vModel.Id, vParams.Count);

        var vStored = await objRegistryRepository.GetAsync(vModel.Id, aCancellationToken).ConfigureAwait(false);
        return vStored ?? vModel;
    }

    /// <inheritdoc />
    public async Task<ComfyWorkflowVersion> AddVersionAsync(Guid aWorkflowId, ComfyAddVersionRequest aRequest, string aOwnerUserId, CancellationToken aCancellationToken = default)
    {
        var vWorkflow = await objWorkflowRepository.GetWorkflowAsync(aWorkflowId, aOwnerUserId, aCancellationToken).ConfigureAwait(false);
        if (vWorkflow is null)
        {
            throw new InvalidOperationException($"Workflow '{aWorkflowId}' was not found.");
        }

        var vParsed = objParser.Parse(aRequest.WorkflowJson);
        if (!vParsed.Ok)
        {
            throw new ArgumentException(vParsed.Error ?? "The workflow JSON could not be parsed.", nameof(aRequest));
        }

        var vParams = objMapper.MapParams(aRequest.WorkflowJson, aRequest.Mappings).ToList();
        var vNumber = await objWorkflowRepository.NextVersionNumberAsync(aWorkflowId, aCancellationToken).ConfigureAwait(false);
        var vVersion = new ComfyWorkflowVersion
        {
            VersionId = Guid.NewGuid(),
            WorkflowId = aWorkflowId,
            VersionNumber = vNumber,
            GraphJson = aRequest.WorkflowJson,
            MappedParamsJson = JsonSerializer.Serialize(vParams, JsonOptions),
            SmokeStatus = "None",
            CreatedUtc = DateTime.UtcNow
        };

        // Adding a version does NOT change any model's pin — a live model keeps serving its pinned version.
        await objWorkflowRepository.InsertVersionAsync(vVersion, aCancellationToken).ConfigureAwait(false);
        return vVersion;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComfyWorkflowVersion>?> ListVersionsAsync(Guid aWorkflowId, string aOwnerUserId, CancellationToken aCancellationToken = default)
    {
        var vWorkflow = await objWorkflowRepository.GetWorkflowAsync(aWorkflowId, aOwnerUserId, aCancellationToken).ConfigureAwait(false);
        if (vWorkflow is null)
        {
            return null;
        }

        return await objWorkflowRepository.ListVersionsAsync(aWorkflowId, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task PinVersionAsync(string aModelId, Guid aVersionId, CancellationToken aCancellationToken = default)
    {
        var vModel = await objRegistryRepository.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Model '{aModelId}' was not found.");
        var vVersion = await objWorkflowRepository.GetVersionAsync(aVersionId, aCancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Workflow version '{aVersionId}' was not found.");

        vModel.WorkflowRef = vVersion.VersionId.ToString();
        await objRegistryRepository.UpsertAsync(vModel, aCancellationToken).ConfigureAwait(false);
        objLogger.LogInformation("Pinned model {ModelId} to workflow version {VersionId} (v{Number})", aModelId, aVersionId, vVersion.VersionNumber);
    }

    /// <inheritdoc />
    public async Task<Guid?> GetServedVersionAsync(string aModelId, CancellationToken aCancellationToken = default)
    {
        var vModel = await objRegistryRepository.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false);
        if (vModel is null || string.IsNullOrWhiteSpace(vModel.WorkflowRef))
        {
            return null;
        }

        return Guid.TryParse(vModel.WorkflowRef, out var vVersionId) ? vVersionId : null;
    }

    /// <inheritdoc />
    public async Task<ComfySmokeResult> RunSmokeAsync(string aModelId, CancellationToken aCancellationToken = default)
    {
        var vVersion = await ResolvePinnedVersionAsync(aModelId, aCancellationToken).ConfigureAwait(false);
        var vResult = new ComfySmokeResult { VersionId = vVersion.VersionId };

        if (objOptions.SandboxSyntheticFallback)
        {
            // Dev/personal-only offline fallback so the go-live gate can be exercised without a live ComfyUI.
            vResult.Passed = true;
            vResult.Status = "Passed";
            vResult.Message = "Sandbox smoke passed (synthetic fallback — no live ComfyUI).";
        }
        else if (!objOptions.IsConfigured)
        {
            vResult.Passed = false;
            vResult.Status = "Degraded";
            vResult.Message = ComfyUiOptions.NotConfiguredMessage;
        }
        else
        {
            // A base URL is configured but the live sandbox run is driven by the ComfyUI worker,
            // which is not exercised here; report a degraded verdict so the gate keeps blocking
            // until a real passing run is wired.
            vResult.Passed = false;
            vResult.Status = "Degraded";
            vResult.Message = "Sandbox smoke could not complete against the configured ComfyUI instance; go-live remains blocked.";
        }

        await objWorkflowRepository.UpdateSmokeStatusAsync(vVersion.VersionId, vResult.Status, vResult.Message, aCancellationToken).ConfigureAwait(false);
        objLogger.LogInformation("Sandbox smoke for model {ModelId} version {VersionId}: {Status}", aModelId, vVersion.VersionId, vResult.Status);
        return vResult;
    }

    /// <inheritdoc />
    public async Task<RegistryModel> GoLiveAsync(string aModelId, CancellationToken aCancellationToken = default)
    {
        var vModel = await objRegistryRepository.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Model '{aModelId}' was not found.");
        var vVersion = await ResolvePinnedVersionAsync(aModelId, aCancellationToken).ConfigureAwait(false);

        // The gate: a workflow cannot be registered LIVE (IsReady=true) without a passing sandbox smoke.
        if (!string.Equals(vVersion.SmokeStatus, "Passed", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Cannot go live — the pinned workflow version has no passing sandbox smoke. " +
                "Run a passing smoke (POST .../smoke) before going live.");
        }

        vModel.IsReady = true;
        await objRegistryRepository.UpsertAsync(vModel, aCancellationToken).ConfigureAwait(false);
        objLogger.LogInformation("Model {ModelId} went live (IsReady=true) on version {VersionId}", aModelId, vVersion.VersionId);

        var vStored = await objRegistryRepository.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false);
        return vStored ?? vModel;
    }

    // ---- importing from the connected ComfyUI ----

    private const string NotConnectedMessage = "No ComfyUI is connected. Connect one in Hardware and Setup first.";

    /// <summary>Asks the connected ComfyUI what it holds (<c>/object_info</c>); cached for a minute. Null when none is connected or it does not answer.</summary>
    private async Task<ComfyNodeCatalog?> ReadCatalogAsync(CancellationToken aCancellationToken)
    {
        if (objApiClient is null || !objOptions.IsConfigured)
        {
            return null;
        }

        var vBaseUrl = objOptions.BaseUrl.TrimEnd('/');
        if (objCatalogCache is not null && string.Equals(objCatalogBaseUrl, vBaseUrl, StringComparison.OrdinalIgnoreCase) && DateTime.UtcNow - objCatalogReadUtc < TimeSpan.FromSeconds(60))
        {
            return objCatalogCache;
        }

        try
        {
            using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vTimeout.CancelAfter(TimeSpan.FromSeconds(30));
            objCatalogCache = ComfyNodeCatalog.Parse(await objApiClient.GetObjectInfoAsync(vTimeout.Token).ConfigureAwait(false));
            objCatalogBaseUrl = vBaseUrl;
            objCatalogReadUtc = DateTime.UtcNow;
            return objCatalogCache;
        }
        catch (Exception vException) when (vException is ComfyApiException or TaskCanceledException or JsonException)
        {
            objLogger.LogWarning("ComfyUI at {BaseUrl} could not be asked what it holds: {Message}", objOptions.BaseUrl, vException.Message);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<ComfyWorkflowSourceList> ListSourcesAsync(CancellationToken aCancellationToken = default)
    {
        var vList = new ComfyWorkflowSourceList();
        if (objApiClient is null || !objOptions.IsConfigured)
        {
            vList.Message = NotConnectedMessage;
            return vList;
        }

        try
        {
            foreach (var vSaved in await objApiClient.ListSavedAsync(aCancellationToken).ConfigureAwait(false))
            {
                vList.Items.Add(new ComfyWorkflowSource { Source = "saved", Name = vSaved, Title = Path.GetFileNameWithoutExtension(vSaved), Group = "Saved in ComfyUI" });
            }

            foreach (var (vGroup, vName, vTitle) in await objApiClient.ListTemplatesAsync(aCancellationToken).ConfigureAwait(false))
            {
                vList.Items.Add(new ComfyWorkflowSource { Source = "template", Name = vName, Title = vTitle, Group = vGroup });
            }

            vList.Connected = true;
            vList.Message = vList.Items.Count == 0 ? "This ComfyUI lists no templates and no saved workflows." : $"{vList.Items.Count} workflows in this ComfyUI.";
        }
        catch (Exception vException) when (vException is ComfyApiException or JsonException or TaskCanceledException)
        {
            vList.Connected = false;
            vList.Message = vException.Message;
        }

        return vList;
    }

    /// <inheritdoc />
    public async Task<ComfyConvertResult> FetchAsync(ComfyFetchRequest aRequest, CancellationToken aCancellationToken = default)
    {
        if (objApiClient is null || !objOptions.IsConfigured)
        {
            return new ComfyConvertResult { Ok = false, Error = NotConnectedMessage };
        }

        if (string.IsNullOrWhiteSpace(aRequest.Name))
        {
            return new ComfyConvertResult { Ok = false, Error = "Pick a workflow first." };
        }

        string vText;
        try
        {
            vText = aRequest.Source == "saved"
                ? await objApiClient.GetSavedAsync(aRequest.Name, aCancellationToken).ConfigureAwait(false)
                : await objApiClient.GetTemplateAsync(aRequest.Name, aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is ComfyApiException or TaskCanceledException)
        {
            return new ComfyConvertResult { Ok = false, Error = $"ComfyUI would not give '{aRequest.Name}': {vException.Message}" };
        }

        var vResult = await ConvertTextAsync(vText, aRequest.Purpose, aCancellationToken).ConfigureAwait(false);
        vResult.Name = Path.GetFileNameWithoutExtension(aRequest.Name);
        return vResult;
    }

    /// <inheritdoc />
    public Task<ComfyConvertResult> ConvertAsync(ComfyConvertRequest aRequest, CancellationToken aCancellationToken = default)
        => ConvertTextAsync(aRequest.WorkflowJson, aRequest.Purpose, aCancellationToken);

    private async Task<ComfyConvertResult> ConvertTextAsync(string aText, string? aPurpose, CancellationToken aCancellationToken)
    {
        if (string.IsNullOrWhiteSpace(aText))
        {
            return new ComfyConvertResult { Ok = false, Error = "The workflow is empty. Paste a ComfyUI workflow or pick one." };
        }

        var vFormat = ComfyWorkflowConverter.DetectFormat(aText);
        var vCatalog = vFormat == "ui" ? await ReadCatalogAsync(aCancellationToken).ConfigureAwait(false) : null;
        var vConversion = objConverter.Convert(aText, vCatalog, new ComfyConvertOptions { ReviveBypassedLoaders = ComfyPurpose.NeedsPictureIn(aPurpose) });
        var vWarnings = vConversion.Warnings.ToList();
        if (vConversion.Ok && vFormat == "ui" && vCatalog is null)
        {
            vWarnings.Add("No ComfyUI answered, so the settings were read from the names saved in the workflow. Connect ComfyUI and import again for a check against what it has.");
        }

        return new ComfyConvertResult
        {
            Ok = vConversion.Ok,
            Error = vConversion.Error,
            Format = vConversion.Format,
            WorkflowJson = vConversion.ApiJson,
            Warnings = vWarnings
        };
    }

    /// <inheritdoc />
    public async Task<ComfyChoicesResult> GetChoicesAsync(ComfyChoicesRequest aRequest, CancellationToken aCancellationToken = default)
    {
        var vCatalog = await ReadCatalogAsync(aCancellationToken).ConfigureAwait(false);
        var vResult = new ComfyChoicesResult { Connected = vCatalog is not null };
        if (!objParser.Parse(aRequest.WorkflowJson).Ok)
        {
            return vResult;
        }

        vResult.Inputs = ComfyMacFixes.Scan(aRequest.WorkflowJson, vCatalog);
        vResult.Suggested = ComfyPurpose.Suggest(aRequest.WorkflowJson, aRequest.Purpose);
        return vResult;
    }

    private async Task<ComfyWorkflowVersion> ResolvePinnedVersionAsync(string aModelId, CancellationToken aCancellationToken)
    {
        var vModel = await objRegistryRepository.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Model '{aModelId}' was not found.");

        if (string.IsNullOrWhiteSpace(vModel.WorkflowRef) || !Guid.TryParse(vModel.WorkflowRef, out var vVersionId))
        {
            throw new InvalidOperationException($"Model '{aModelId}' is not pinned to a ComfyUI workflow version.");
        }

        return await objWorkflowRepository.GetVersionAsync(vVersionId, aCancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"The pinned workflow version '{vVersionId}' for model '{aModelId}' was not found.");
    }
}
