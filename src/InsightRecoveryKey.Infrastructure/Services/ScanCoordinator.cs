using System.Diagnostics;
using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;

namespace InsightRecoveryKey.Infrastructure.Services;

public sealed class ScanCoordinator : IScanCoordinator
{
    private readonly IReadOnlyList<IRecoveryProvider> _providers;
    private readonly AllowlistLogger _logger;

    public ScanCoordinator(IEnumerable<IRecoveryProvider> providers, AllowlistLogger logger)
    {
        _providers = providers.ToList();
        _logger = logger;
    }

    public IReadOnlyList<ProviderCapability> GetAllCapabilities() =>
        _providers.Select(p => p.Capability).ToList();

    public IReadOnlyList<ProviderCapability> GetCapabilitiesForSource(ScanSourceType sourceType) =>
        _providers.Where(p => p.Supports(sourceType)).Select(p => p.Capability).ToList();

    public async Task<ScanSummary> RunScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var allResults = new List<RecoveryResult>();
        var warnings = new List<string>();

        var activeProviders = _providers
            .Where(p => p.Supports(request.SourceType) &&
                        (request.SelectedProviderIds.Count == 0 ||
                         request.SelectedProviderIds.Contains(p.Capability.ProviderId, StringComparer.OrdinalIgnoreCase)))
            .ToList();

        if (activeProviders.Count == 0)
        {
            sw.Stop();
            return new ScanSummary(ScanState.CompletedWithWarnings, allResults, ["No providers matched the selected source."], sw.Elapsed);
        }

        int failedProviders = 0;
        bool cancelled = false;

        foreach (var provider in activeProviders)
        {
            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            var pSw = Stopwatch.StartNew();
            try
            {
                var items = await provider.ScanAsync(request, progress, ct);
                foreach (var item in items)
                {
                    if (item.Category == KeyCategory.ThirdPartySoftware)
                        item.Category = Core.Services.CategoryClassifier.Classify(item.ProductName, item.Publisher, item.ResultKind);
                }
                allResults.AddRange(items);

                bool hasProviderError = items.Any(i => i.ValueAvailability is ValueAvailability.Error or ValueAvailability.AccessDenied);
                if (hasProviderError)
                {
                    failedProviders++;
                    warnings.Add($"{provider.Capability.ProviderId}: completed with access/read warning.");
                }

                _logger.LogEvent("ProviderScanCompleted", provider.Capability.ProviderId, hasProviderError ? "Warning" : "OK", null, items.Count, pSw.ElapsedMilliseconds);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                _logger.LogEvent("ProviderScanCancelled", provider.Capability.ProviderId, "Cancelled", null, allResults.Count, pSw.ElapsedMilliseconds);
                break;
            }
            catch (Exception ex)
            {
                failedProviders++;
                warnings.Add($"{provider.Capability.ProviderId}: {ex.Message}");
                _logger.LogEvent("ProviderScanFailed", provider.Capability.ProviderId, "Error", ex.GetType().Name, 0, pSw.ElapsedMilliseconds);
            }
        }

        sw.Stop();
        ScanState state = cancelled
            ? ScanState.Cancelled
            : (failedProviders > 0 && allResults.Count == 0
                ? ScanState.Failed
                : (failedProviders > 0 || warnings.Count > 0
                    ? ScanState.CompletedWithWarnings
                    : ScanState.Completed));

        return new ScanSummary(state, allResults, warnings, sw.Elapsed);
    }
}
