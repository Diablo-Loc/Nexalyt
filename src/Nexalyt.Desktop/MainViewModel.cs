using System.ComponentModel;
using System.Globalization;
using Nexalyt.Contracts;

namespace Nexalyt.Desktop;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IMeasurementProvider _provider;
    private string _demoText = "Synthetic provider is registered. No hardware data is collected.";

    public MainViewModel(IMeasurementProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _provider = provider;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title { get; } = "Nexalyt — System Performance Suite";

    public string Status { get; } = "Phase 00 · synthetic data · no optimization";

    public string DemoText
    {
        get => _demoText;
        private set
        {
            if (_demoText == value)
            {
                return;
            }

            _demoText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DemoText)));
        }
    }

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        var readings = await _provider.ReadAsync(cancellationToken);
        DemoText = string.Join(Environment.NewLine, readings.Select(reading =>
            string.Create(CultureInfo.InvariantCulture,
                $"{reading.MetricId}: {reading.Value} {reading.Unit} [{reading.Quality}]")));
    }
}
