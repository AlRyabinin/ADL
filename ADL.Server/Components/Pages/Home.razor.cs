using ADL.Server.Services;

namespace ADL.Server.Components.Pages
{
    public partial class Home
    {
        private List<SidOverviewItem> _sids = new();
        private List<DeviceSnapshot> _devices = new();
        private List<SidRuntimeGroup> _sidGroups = new();

        private bool _refreshing;
        private bool _runtimeRunning;

        private string? _error;
        private DateTime _lastUpdate;

        private CancellationTokenSource? _cts;
        private Task? _refreshTask;

        /// <summary>
        /// Группа устройств с одинаковым системным SID.
        /// </summary>
        private sealed record SidRuntimeGroup(
            string Number,
            string Name,
            string? Comment,
            bool IsRegistered,
            IReadOnlyList<DeviceSnapshot> Devices)
        {
            public int DeviceCount => Devices.Count;
        }

        protected override async Task OnInitializedAsync()
        {
            await RefreshDataAsync();

            _cts = new CancellationTokenSource();
            _refreshTask = RefreshRuntimeLoopAsync(_cts.Token);
        }

        /// <summary>
        /// Обновление справочника SID и списка устройств Runtime.
        /// </summary>
        private async Task RefreshDataAsync()
        {
            if(_refreshing)
                return;

            _refreshing = true;
            _error = null;

            try
            {
                _sids = (await Overview.GetSidsAsync()).ToList();
            }
            catch(Exception ex)
            {
                _error = ex.GetBaseException().Message;
            }
            finally
            {
                UpdateRuntimeState();
                _refreshing = false;
            }
        }

        /// <summary>
        /// Получение актуального списка устройств из ADL Runtime.
        /// </summary>
        private void UpdateRuntimeState()
        {
            _devices = Runtime.GetDevices().ToList();
            _runtimeRunning = Runtime.IsRunning;

            BuildSidGroups();

            _lastUpdate = DateTime.Now;
        }

        /// <summary>
        /// Группировка обнаруженных устройств по SystemId.
        /// Номер SID хранится в listSID.PKlistSID в формате char(8).
        /// SystemId преобразуется в тот же формат X8.
        /// </summary>
        private void BuildSidGroups()
        {
            var devicesBySid = _devices
                .GroupBy(x => FormatSid(x.SystemId))
                .ToDictionary(
                    x => x.Key,
                    x => (IReadOnlyList<DeviceSnapshot>)x
                        .OrderBy(d => d.Address)
                        .ThenBy(d => d.Port)
                        .ThenBy(d => d.Block)
                        .ToList());

            var groups = new List<SidRuntimeGroup>();
            var registeredSidNumbers = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            // Сначала показываем SID из справочника.
            foreach(var sid in _sids)
            {
                var number = NormalizeSid(sid.Number);

                devicesBySid.TryGetValue(
                    number,
                    out var devices);

                devices ??= Array.Empty<DeviceSnapshot>();

                groups.Add(new SidRuntimeGroup(
                    number,
                    sid.Name,
                    sid.Comment,
                    true,
                    devices));

                registeredSidNumbers.Add(number);
            }

            // Затем показываем обнаруженные SID,
            // которых пока нет в справочнике.
            foreach(var entry in devicesBySid)
            {
                if(registeredSidNumbers.Contains(entry.Key))
                    continue;

                groups.Add(new SidRuntimeGroup(
                    entry.Key,
                    "SID не зарегистрирован",
                    null,
                    false,
                    entry.Value));
            }

            _sidGroups = groups;
        }

        /// <summary>
        /// Преобразование SystemId в формат PKlistSID.
        /// </summary>
        private static string FormatSid(uint systemId)
        {
            return systemId.ToString("X8");
        }

        /// <summary>
        /// Нормализация значения SID из БД.
        /// </summary>
        private static string NormalizeSid(string? sid)
        {
            return (sid ?? string.Empty)
                .Trim()
                .ToUpperInvariant();
        }

        /// <summary>
        /// Периодическое обновление состояния устройств.
        /// Список берётся непосредственно из Runtime.GetDevices().
        /// </summary>
        private async Task RefreshRuntimeLoopAsync(
            CancellationToken cancellationToken)
        {
            using var timer = new PeriodicTimer(
                TimeSpan.FromSeconds(2));

            try
            {
                while(await timer.WaitForNextTickAsync(cancellationToken))
                {
                    await InvokeAsync(() =>
                    {
                        UpdateRuntimeState();
                        StateHasChanged();
                    });
                }
            }
            catch(OperationCanceledException)
            {
            }
            catch(ObjectDisposedException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            if(_cts == null)
                return;

            await _cts.CancelAsync();

            if(_refreshTask != null)
            {
                try
                {
                    await _refreshTask;
                }
                catch(OperationCanceledException)
                {
                }
            }

            _cts.Dispose();
        }
    }
}
