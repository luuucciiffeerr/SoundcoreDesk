using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SoundcoreDesk.Core;
using SoundcoreDesk.Core.Bluetooth;
using SoundcoreDesk.Core.Protocol;
using Forms = System.Windows.Forms;
using CheckBox = System.Windows.Controls.CheckBox;
using Brush = System.Windows.Media.Brush;
using Application = System.Windows.Application;

namespace SoundcoreDesk.App;

public partial class MainWindow : Window
{
    private readonly SoundcoreDevice _device = new();
    private readonly List<CheckBox> _switches = [];
    private readonly DispatcherTimer _reconnectTimer;
    private readonly DispatcherTimer _scheduledSend;

    private DeviceState? _state;
    private bool _suppress;
    private bool _connecting;
    private bool _allowClose;
    private bool _trayHintShown;

    private DateTime _eqSuppressUntil = DateTime.MinValue;
    private int _reconnectAttempts;
    private Slider[] _eqSliders = [];
    private TextBlock[] _eqValues = [];

    private Forms.NotifyIcon? _tray;

    public MainWindow()
    {
        InitializeComponent();

        _eqSliders = [Eq0, Eq1, Eq2, Eq3, Eq4, Eq5, Eq6, Eq7];
        _eqValues = [EqVal0, EqVal1, EqVal2, EqVal3, EqVal4, EqVal5, EqVal6, EqVal7];

        PresetList.ItemsSource = EqualizerPresets.All;

        _scheduledSend = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _scheduledSend.Tick += async (_, _) =>
        {
            _scheduledSend.Stop();
            await PushSoundModesAsync();
        };

        _reconnectTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _reconnectTimer.Tick += async (_, _) =>
        {
            // Stop hunting for the earbuds after a few tries so an absent device does not
            // keep the control channel busy. Connect re-arms the retries.
            if (_connecting || _device.IsConnected || _reconnectAttempts >= 5)
            {
                return;
            }

            await ConnectAsync(silent: true);
        };
        _reconnectTimer.Start();

        WireSwitches();
        CreateTrayIcon();

        _device.StateUpdated += state => Dispatcher.BeginInvoke(() => ApplyState(state));
        _device.ConnectionChanged += connected => Dispatcher.BeginInvoke(() => OnConnectionChanged(connected));
        _device.PacketLogged += line => Dispatcher.BeginInvoke(() => AppendLog(line));

        Loaded += async (_, _) =>
        {
            ApplyRoundedCorners();
            FitToWorkArea();
            await ConnectAsync();
        };

        Closing += OnClosing;
    }

    // ---------------------------------------------------------------- connection

    private async Task ConnectAsync(bool silent = false)
    {
        if (_connecting || _device.IsConnected)
        {
            return;
        }

        _connecting = true;
        ConnectButton.IsEnabled = false;
        if (!silent)
        {
            SetStatus("Searching...", StatusKind.Pending);
        }

        try
        {
            if (!BluetoothDiscovery.IsBluetoothRadioOn())
            {
                SetStatus("Bluetooth is off", StatusKind.Error);
                return;
            }

            var paired = await BluetoothDiscovery.GetPairedDevicesAsync();
            var target = paired
                .Where(d => d.LooksLikeSoundcore)
                .OrderByDescending(d => d.Connected)
                .FirstOrDefault();

            if (target is null)
            {
                SetStatus("No earbuds found", StatusKind.Error);
                return;
            }

            RailDeviceName.Text = target.Name;
            RailDeviceMac.Text = target.MacAddress;
            SetStatus("Connecting...", StatusKind.Pending);

            await _device.ConnectAsync(target);
            _reconnectAttempts = 0;
            SetStatus("Connected", StatusKind.Ok);
        }
        catch (Exception ex)
        {
            _reconnectAttempts++;
            SetStatus(_reconnectAttempts > 2 ? "Not reachable" : "Connection failed", StatusKind.Error);
            AppendLog("!! " + ex.Message);
        }
        finally
        {
            _connecting = false;
            ConnectButton.IsEnabled = !_device.IsConnected;
        }
    }

    private void OnConnectionChanged(bool connected)
    {
        ConnectButton.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
        RailDisconnectButton.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        ConnectButton.IsEnabled = true;
        DisconnectButton.IsEnabled = connected;

        if (connected)
        {
            _reconnectAttempts = 0;
            SetStatus("Connected", StatusKind.Ok);
            InfoTransport.Text = _device.TransportName;
        }
        else
        {
            SetStatus("Disconnected", StatusKind.Error);
            ClearLiveValues();
        }

        UpdateTrayMenu();
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        _reconnectAttempts = 0;
        await ConnectAsync();
    }

    private async void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        await _device.DisconnectAsync();
        SetStatus("Disconnected", StatusKind.Error);
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _device.RefreshAsync();
        }
        catch (Exception ex)
        {
            AppendLog("!! refresh failed: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------- state

    private void ApplyState(DeviceState state)
    {
        _state = state;
        if (!IsLoaded) return;

        _suppress = true;
        try
        {
            ApplyBattery(state);

            var modes = state.SoundModes;
            ModeAnc.IsChecked = modes.Ambient == AmbientSoundMode.NoiseCanceling;
            ModeTransparency.IsChecked = modes.Ambient == AmbientSoundMode.Transparency;
            ModeNormal.IsChecked = modes.Ambient == AmbientSoundMode.Normal;

            AncOptions.Visibility = modes.Ambient == AmbientSoundMode.NoiseCanceling ? Visibility.Visible : Visibility.Collapsed;
            TransparencyOptions.Visibility = modes.Ambient == AmbientSoundMode.Transparency ? Visibility.Visible : Visibility.Collapsed;

            ModeAdaptive.IsChecked = modes.NoiseCancelingMode == NoiseCancelingMode.Adaptive;
            ModeManual.IsChecked = modes.NoiseCancelingMode == NoiseCancelingMode.Manual;
            ModeTransport.IsChecked = modes.NoiseCancelingMode == NoiseCancelingMode.Transportation;

            AdaptivePanel.Visibility = modes.NoiseCancelingMode == NoiseCancelingMode.Adaptive ? Visibility.Visible : Visibility.Collapsed;
            ManualPanel.Visibility = modes.NoiseCancelingMode == NoiseCancelingMode.Manual ? Visibility.Visible : Visibility.Collapsed;
            TransportPanel.Visibility = modes.NoiseCancelingMode == NoiseCancelingMode.Transportation ? Visibility.Visible : Visibility.Collapsed;

            AdaptiveSlider.Value = modes.AdaptiveNoiseCanceling;
            ManualSlider.Value = modes.ManualNoiseCanceling;
            AdaptiveValue.Text = modes.AdaptiveNoiseCanceling.ToString();
            ManualValue.Text = modes.ManualNoiseCanceling.ToString();
            EnvironmentSwitch.IsChecked = modes.EnvironmentDetection;
            WindNoiseSwitch.IsChecked = modes.WindNoiseSuppression;
            WindNoiseSwitchTransparency.IsChecked = modes.WindNoiseSuppression;
            VocalSwitch.IsChecked = modes.Transparency == TransparencyMode.VocalMode;

            TpPlane.IsChecked = modes.Transportation == TransportationMode.Plane;
            TpTrain.IsChecked = modes.Transportation == TransportationMode.Train;
            TpBus.IsChecked = modes.Transportation == TransportationMode.Bus;
            TpCar.IsChecked = modes.Transportation == TransportationMode.Car;

            AmbientSummary.Text = modes.Ambient switch
            {
                AmbientSoundMode.NoiseCanceling => modes.NoiseCancelingMode switch
                {
                    NoiseCancelingMode.Adaptive => $"Adaptive · level {modes.AdaptiveNoiseCanceling}",
                    NoiseCancelingMode.Manual => $"Manual · level {modes.ManualNoiseCanceling}",
                    _ => "Transport · " + modes.Transportation,
                },
                AmbientSoundMode.Transparency => modes.Transparency == TransparencyMode.VocalMode ? "Vocal mode" : "Full transparency",
                _ => "Noise cancelling off",
            };

            var preset = EqualizerPresets.FindById(state.EqualizerPresetId);
            EqProfileName.Text = preset?.Name ?? "Custom";
            if (DateTime.UtcNow >= _eqSuppressUntil)
            {
                SelectPreset(preset);
                for (var i = 0; i < _eqSliders.Length; i++)
                {
                    _eqSliders[i].Value = state.EqualizerBands[i] / 10.0;
                    UpdateEqLabel(i);
                }
            }

            GamingSwitch.IsChecked = state.GamingMode;
            SurroundSwitch.IsChecked = state.SurroundSound;
            LdacSwitch.IsChecked = state.Ldac;
            AutoPlayPauseSwitch.IsChecked = state.AutoPlayPause;
            TouchToneSwitch.IsChecked = state.TouchTone;
            WearingToneSwitch.IsChecked = state.WearingTone;
            TouchLockSwitch.IsChecked = state.TouchLock;
            LowBatterySwitch.IsChecked = state.LowBatteryPrompt;
            LeakCompSwitch.IsChecked = state.SoundLeakCompensation;

            ApoOff.IsChecked = !state.AutoPowerOff;
            Apo10.IsChecked = state.AutoPowerOff && state.AutoPowerOffIndex == 0;
            Apo20.IsChecked = state.AutoPowerOff && state.AutoPowerOffIndex == 1;
            Apo30.IsChecked = state.AutoPowerOff && state.AutoPowerOffIndex == 2;
            Apo60.IsChecked = state.AutoPowerOff && state.AutoPowerOffIndex == 3;

            VolumeLimitSwitch.IsChecked = state.LimitHighVolume;
            VolumeLimitSlider.Value = Math.Clamp(state.VolumeLimitDb, 75, 100);
            VolumeLimitValue.Text = $"{state.VolumeLimitDb} dB";

            InfoName.Text = _device.DeviceInfo?.Name ?? "--";
            InfoAddress.Text = _device.DeviceInfo?.MacAddress ?? "--";
            InfoTransport.Text = _device.TransportName;
            InfoHost.Text = state.HostIsRightEarbud ? "Right earbud" : "Left earbud";
            InfoSerial.Text = string.IsNullOrWhiteSpace(state.SerialNumber) ? "--" : state.SerialNumber;
            InfoFirmware.Text = state.FirmwareLeft == state.FirmwareRight
                ? state.FirmwareLeft ?? "--"
                : $"L {state.FirmwareLeft ?? "--"} / R {state.FirmwareRight ?? "--"}";
            InfoMultipoint.Text = state.DualConnections ? "Enabled" : "Disabled";
            InfoProtocol.Text = $"A3947 · state {state.RawBodyLength} bytes";

            UpdateTrayMenu();
        }
        finally
        {
            _suppress = false;
        }
    }

    private void SelectPreset(EqualizerPreset? preset)
    {
        if (preset is null)
        {
            PresetList.SelectedIndex = -1;
            return;
        }

        for (var i = 0; i < EqualizerPresets.All.Count; i++)
        {
            if (EqualizerPresets.All[i].Id == preset.Id)
            {
                PresetList.SelectedIndex = i;
                PresetList.ScrollIntoView(PresetList.Items[i]);
                return;
            }
        }

        PresetList.SelectedIndex = -1;
    }

    private void ApplyBattery(DeviceState state)
    {
        var left = Math.Clamp(state.LeftBattery, 0, 5) * 20;
        var right = Math.Clamp(state.RightBattery, 0, 5) * 20;
        var @case = Math.Clamp(state.CaseBattery, 0, 5) * 20;

        RailBarLeft.Value = left;
        RailBatLeft.Text = left + "%";
        RailBarRight.Value = right;
        RailBatRight.Text = right + "%";
        RailBarCase.Value = @case;
        RailBatCase.Text = @case + "%";

        InfoBarLeft.Value = left;
        InfoBatLeft.Text = left + "%";
        InfoBarRight.Value = right;
        InfoBatRight.Text = right + "%";
        InfoBarCase.Value = @case;
        InfoBatCase.Text = @case + "%";

        InfoChargeLeft.Text = state.LeftCharging ? "Charging" : "";
        InfoChargeRight.Text = state.RightCharging ? "Charging" : "";
    }

    private void ClearLiveValues()
    {
        RailBarLeft.Value = RailBarRight.Value = RailBarCase.Value = 0;
        RailBatLeft.Text = RailBatRight.Text = RailBatCase.Text = "--";
        InfoBatLeft.Text = InfoBatRight.Text = InfoBatCase.Text = "--";
        InfoBarLeft.Value = InfoBarRight.Value = InfoBarCase.Value = 0;
    }

    private void UpdateEqLabel(int index)
    {
        var value = _eqSliders[index].Value;
        _eqValues[index].Text = value.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- sound modes

    private async void Ambient_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress || _state is null || AncOptions is null) return;

        var mode = ReferenceEquals(sender, ModeAnc) ? AmbientSoundMode.NoiseCanceling
            : ReferenceEquals(sender, ModeTransparency) ? AmbientSoundMode.Transparency
            : AmbientSoundMode.Normal;

        _state.SoundModes.Ambient = mode;
        AncOptions.Visibility = mode == AmbientSoundMode.NoiseCanceling ? Visibility.Visible : Visibility.Collapsed;
        TransparencyOptions.Visibility = mode == AmbientSoundMode.Transparency ? Visibility.Visible : Visibility.Collapsed;
        await PushSoundModesAsync();
    }

    private async void NcMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress || _state is null || AdaptivePanel is null) return;

        var mode = ReferenceEquals(sender, ModeAdaptive) ? NoiseCancelingMode.Adaptive
            : ReferenceEquals(sender, ModeTransport) ? NoiseCancelingMode.Transportation
            : NoiseCancelingMode.Manual;

        _state.SoundModes.NoiseCancelingMode = mode;
        AdaptivePanel.Visibility = mode == NoiseCancelingMode.Adaptive ? Visibility.Visible : Visibility.Collapsed;
        ManualPanel.Visibility = mode == NoiseCancelingMode.Manual ? Visibility.Visible : Visibility.Collapsed;
        TransportPanel.Visibility = mode == NoiseCancelingMode.Transportation ? Visibility.Visible : Visibility.Collapsed;
        await PushSoundModesAsync();
    }

    private async void Transport_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress || _state is null) return;

        _state.SoundModes.Transportation = ReferenceEquals(sender, TpTrain) ? TransportationMode.Train
            : ReferenceEquals(sender, TpBus) ? TransportationMode.Bus
            : ReferenceEquals(sender, TpCar) ? TransportationMode.Car
            : TransportationMode.Plane;

        await PushSoundModesAsync();
    }

    private void AncLevel_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_state is null) return;

        AdaptiveValue.Text = ((int)AdaptiveSlider.Value).ToString();
        ManualValue.Text = ((int)ManualSlider.Value).ToString();
        if (_suppress) return;

        _state.SoundModes.AdaptiveNoiseCanceling = (int)AdaptiveSlider.Value;
        _state.SoundModes.ManualNoiseCanceling = (int)ManualSlider.Value;
        ScheduleSoundModeSend();
    }

    private void ScheduleSoundModeSend()
    {
        if (!_device.IsConnected) return;
        _scheduledSend.Stop();
        _scheduledSend.Start();
    }

    private async Task PushSoundModesAsync()
    {
        if (_state is null || !_device.IsConnected) return;
        try
        {
            await _device.SetSoundModesAsync(_state.SoundModes);
        }
        catch (Exception ex)
        {
            AppendLog("!! sound modes: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------- equalizer

    private async void EqSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is not Slider slider || _eqValues.Length == 0) return;
        if (!int.TryParse(slider.Tag?.ToString(), out var index) || index >= _eqValues.Length) return;

        UpdateEqLabel(index);

        if (_suppress || _state is null) return;

        _state.EqualizerPresetId = EqualizerPresets.CustomPresetId;
        EqProfileName.Text = "Custom";
        if (PresetList.SelectedIndex >= 0)
        {
            var restore = _suppress;
            _suppress = true;
            PresetList.SelectedIndex = -1;
            _suppress = restore;
        }

        await PushEqualizerAsync();
    }

    private async void PresetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || _state is null || PresetList.SelectedItem is not EqualizerPreset preset) return;

        _eqSuppressUntil = DateTime.UtcNow.AddMilliseconds(1200);
        _suppress = true;
        try
        {
            for (var i = 0; i < _eqSliders.Length; i++)
            {
                _eqSliders[i].Value = preset.Values[i] / 10.0;
                UpdateEqLabel(i);
            }
        }
        finally
        {
            _suppress = false;
        }

        _state.EqualizerPresetId = preset.Id;
        EqProfileName.Text = preset.Name;
        await PushEqualizerAsync();
    }

    private async void Flatten_Click(object sender, RoutedEventArgs e)
    {
        if (_state is null) return;

        _eqSuppressUntil = DateTime.UtcNow.AddMilliseconds(1200);
        _suppress = true;
        try
        {
            for (var i = 0; i < _eqSliders.Length; i++)
            {
                _eqSliders[i].Value = 0;
                UpdateEqLabel(i);
            }
        }
        finally
        {
            _suppress = false;
        }

        SelectPreset(EqualizerPresets.FindById(0));
        _state.EqualizerPresetId = EqualizerPresets.FindById(0)?.Id ?? 0;
        EqProfileName.Text = "Soundcore Signature";
        await PushEqualizerAsync();
    }

    private async Task PushEqualizerAsync()
    {
        if (_state is null || !_device.IsConnected) return;

        var bands = _eqSliders.Select(s => (int)Math.Round(s.Value * 10)).ToArray();
        var full = new int[EqualizerPresets.BandCount];
        Array.Copy(bands, full, bands.Length);
        full[8] = 0;
        full[9] = -120;

        _state.EqualizerBands = full;
        _eqSuppressUntil = DateTime.UtcNow.AddMilliseconds(700);

        try
        {
            await _device.SetEqualizerAsync(_state.EqualizerPresetId, full);
        }
        catch (Exception ex)
        {
            AppendLog("!! equalizer: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------- switches

    private void WireSwitches()
    {
        Wire(GamingSwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetGamingMode, v));
        Wire(SurroundSwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetSurroundSound, v));
        Wire(LdacSwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetLdac, v));
        Wire(AutoPlayPauseSwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetAutoPlayPause, v));
        Wire(TouchToneSwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetTouchTone, v));
        Wire(WearingToneSwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetWearingTone, v));
        Wire(TouchLockSwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetTouchLock, v));
        Wire(LowBatterySwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetLowBatteryPrompt, v));
        Wire(LeakCompSwitch, v => _device.SetFlagAsync(SoundcoreCommand.SetSoundLeakCompensation, v));
        Wire(WindNoiseSwitch, v => { UpdateModes(m => m.WindNoiseSuppression = v); return Task.CompletedTask; });
        Wire(WindNoiseSwitchTransparency, v => { UpdateModes(m => m.WindNoiseSuppression = v); return Task.CompletedTask; });
        Wire(EnvironmentSwitch, v => { UpdateModes(m => m.EnvironmentDetection = v); return Task.CompletedTask; });
        Wire(VocalSwitch, v => { UpdateModes(x => x.Transparency = v ? TransparencyMode.VocalMode : TransparencyMode.FullyTransparent); return Task.CompletedTask; });
        Wire(VolumeLimitSwitch, v => SendAsync(() => _device.SetVolumeLimitAsync(v, (int)VolumeLimitSlider.Value)));
    }

    private void Wire(CheckBox box, Func<bool, Task> apply)
    {
        _switches.Add(box);
        box.Checked += async (_, _) =>
        {
            if (_suppress) return;
            await SafeApply(() => apply(true));
        };
        box.Unchecked += async (_, _) =>
        {
            if (_suppress) return;
            await SafeApply(() => apply(false));
        };
    }

    private void UpdateModes(Action<SoundModes> change)
    {
        if (_suppress || _state is null) return;
        change(_state.SoundModes);
        ScheduleSoundModeSend();
    }

    private async void AutoPowerOff_Checked(object sender, RoutedEventArgs e)
    {
        if (_suppress || _state is null || ApoOff is null) return;

        int? index = ReferenceEquals(sender, Apo10) ? 0
            : ReferenceEquals(sender, Apo20) ? 1
            : ReferenceEquals(sender, Apo30) ? 2
            : ReferenceEquals(sender, Apo60) ? 3
            : null;

        _state.AutoPowerOff = index is not null;
        _state.AutoPowerOffIndex = index ?? 0;
        await SendAsync(() => _device.SetAutoPowerOffAsync(index is not null, index ?? 0));
    }

    private void VolumeLimit_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (VolumeLimitValue is null) return;
        var value = (int)e.NewValue;
        VolumeLimitValue.Text = $"{value} dB";
        if (_suppress || _state is null || VolumeLimitSwitch.IsChecked != true) return;

        var timer = _scheduledSend;
        timer.Stop();
        ScheduleVolumeLimitSend(value);
    }

    private DateTime _volumeLimitSendAt;

    private async void ScheduleVolumeLimitSend(int db)
    {
        _volumeLimitSendAt = DateTime.UtcNow.AddMilliseconds(250);
        await Task.Delay(260);
        if (DateTime.UtcNow < _volumeLimitSendAt) return;
        await SendAsync(() => _device.SetVolumeLimitAsync(true, db));
    }

    private async Task SafeApply(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            AppendLog("!! " + ex.Message);
        }
    }

    private async Task SendAsync(Func<Task> action)
    {
        if (!_device.IsConnected) return;
        await SafeApply(async () =>
        {
            await action();
            await Task.CompletedTask;
        });
    }

    // ---------------------------------------------------------------- chrome

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => HideToTray();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _tray?.Dispose();
        _reconnectTimer.Stop();
        _device.DisposeAsync().AsTask().Wait(1000);
    }

    private void HideToTray()
    {
        Hide();
        if (!_trayHintShown)
        {
            _trayHintShown = true;
            _tray?.ShowBalloonTip(2500, "SoundcoreDesk is still running",
                "Use the tray icon to reopen or quit.", Forms.ToolTipIcon.Info);
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (SoundPage is null || ControlsPage is null || DevicePage is null)
        {
            return;
        }

        SoundPage.Visibility = ReferenceEquals(sender, NavSound) ? Visibility.Visible : Visibility.Collapsed;
        ControlsPage.Visibility = ReferenceEquals(sender, NavControls) ? Visibility.Visible : Visibility.Collapsed;
        DevicePage.Visibility = ReferenceEquals(sender, NavDevice) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e) => LogBox.Clear();

    private void AppendLog(string line)
    {
        LogBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine);
        if (LogBox.LineCount > 400)
        {
            var text = LogBox.Text;
            var cut = text.IndexOf('\n', text.Length / 3);
            if (cut > 0)
            {
                LogBox.Text = text[(cut + 1)..];
            }
        }

        if (DevicePage.Visibility == Visibility.Visible)
        {
            LogBox.ScrollToEnd();
        }
    }

    private enum StatusKind { Ok, Pending, Error }

    private void SetStatus(string text, StatusKind kind)
    {
        StatusText.Text = text;
        StatusDot.Fill = kind switch
        {
            StatusKind.Ok => (Brush)FindResource("SuccessBrush"),
            StatusKind.Pending => (Brush)FindResource("WarningBrush"),
            _ => (Brush)FindResource("FaintBrush"),
        };
    }

    // ---------------------------------------------------------------- tray

    private void CreateTrayIcon()
    {
        try
        {
            _tray = new Forms.NotifyIcon
            {
                Text = "SoundcoreDesk",
                Icon = BuildTrayIcon(),
                Visible = true,
            };
            _tray.DoubleClick += (_, _) => ShowWindow();
            BuildTrayMenu();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Tray icon unavailable: " + ex.Message);
        }
    }

    private static System.Drawing.Icon BuildTrayIcon()
    {
        using var bitmap = new System.Drawing.Bitmap(32, 32);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.Clear(System.Drawing.Color.Transparent);
            using var background = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(11, 13, 17));
            using var accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(76, 141, 255));
            graphics.FillEllipse(background, 0, 0, 31, 31);
            graphics.FillRectangle(accent, 9, 16, 3, 7);
            graphics.FillRectangle(accent, 14, 8, 3, 15);
            graphics.FillRectangle(accent, 19, 12, 3, 11);
        }

        var handle = bitmap.GetHicon();
        return System.Drawing.Icon.FromHandle(handle);
    }

    private Forms.ToolStripMenuItem? _trayAmbient;
    private Forms.ToolStripMenuItem? _trayTransparency;
    private Forms.ToolStripMenuItem? _trayNormal;

    private void BuildTrayMenu()
    {
        if (_tray is null) return;

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open SoundcoreDesk", null, (_, _) => ShowWindow());

        _trayAmbient = new Forms.ToolStripMenuItem("Noise cancelling");
        _trayAmbient.Click += async (_, _) => await SetAmbientFromTrayAsync(AmbientSoundMode.NoiseCanceling);
        _trayTransparency = new Forms.ToolStripMenuItem("Transparency");
        _trayTransparency.Click += async (_, _) => await SetAmbientFromTrayAsync(AmbientSoundMode.Transparency);
        _trayNormal = new Forms.ToolStripMenuItem("Normal");
        _trayNormal.Click += async (_, _) => await SetAmbientFromTrayAsync(AmbientSoundMode.Normal);

        menu.Items.Add(_trayAmbient);
        menu.Items.Add(_trayTransparency);
        menu.Items.Add(_trayNormal);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) =>
        {
            _allowClose = true;
            Close();
            Application.Current.Shutdown();
        });

        menu.Opening += (_, _) =>
        {
            var connected = _device.IsConnected;
            if (_trayAmbient is not null) _trayAmbient.Enabled = connected;
            if (_trayTransparency is not null) _trayTransparency.Enabled = connected;
            if (_trayNormal is not null) _trayNormal.Enabled = connected;
        };

        _tray.ContextMenuStrip = menu;
    }

    private void UpdateTrayMenu()
    {
        // Menu contents are static; enabled state is refreshed when the menu opens.
    }

    private async Task SetAmbientFromTrayAsync(AmbientSoundMode mode)
    {
        if (_state is null) return;
        _state.SoundModes.Ambient = mode;
        await PushSoundModesAsync();
        await _device.RefreshAsync();
    }

    private void ShowWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    // ---------------------------------------------------------------- window styling

    private void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(MinWidth, area.Width - 60));
        Height = Math.Min(Height, Math.Max(MinHeight, area.Height - 60));
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
    }

    private void ApplyRoundedCorners()
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var preference = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(handle, 33, ref preference, sizeof(int));
        }
        catch
        {
            // Older Windows builds ignore this.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
