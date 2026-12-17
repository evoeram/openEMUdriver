using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace OpenEmuPanel
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct EmuPanelStatus
    {
        public uint current_rate;
        public int rate_valid;
        public int clock_source;
        public int clock_valid;
        public int spdif_format;
        public int spdif_valid;
        public int soft_limit;
        public int soft_limit_valid;
        public int digital_locked;
        public int digital_lock_valid;
        public uint digital_rate;
        public int digital_rate_valid;
        public int input_channels;
        public int output_channels;
    }

    internal static class Core
    {
        private const string Dll = "openEMUPanelCore.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr EmuPanel_Create();
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern void EmuPanel_Destroy(IntPtr handle);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int EmuPanel_Refresh(IntPtr handle);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int EmuPanel_IsOpen(IntPtr handle);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int EmuPanel_GetDeviceName(IntPtr handle, StringBuilder name, int capacity);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int EmuPanel_GetRates(IntPtr handle, [Out] uint[] rates, int capacity);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int EmuPanel_GetStatus(IntPtr handle, out EmuPanelStatus status);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int EmuPanel_SetRate(IntPtr handle, uint rate);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int EmuPanel_SetClockSource(IntPtr handle, int source);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int EmuPanel_SetSpdifFormat(IntPtr handle, int format);
        [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
        public static extern int EmuPanel_SetSoftLimit(IntPtr handle, int on);
    }

    internal sealed class RateOption
    {
        public readonly uint Rate;
        public readonly string Text;
        public RateOption(uint rate)
        {
            Rate = rate;
            Text = String.Format("{0:N0} Hz", rate);
        }
        public override string ToString() { return Text; }
    }

    internal sealed class PanelController
    {
        private const string OkColor = "#16A34A";
        private const string InfoColor = "#2563EB";
        private const string WarnColor = "#D97706";
        private const string ErrorColor = "#DC2626";
        private const string MutedColor = "#64748B";

        private readonly Window window;
        private readonly IntPtr handle;
        private readonly DispatcherTimer timer;
        private bool loading;

        private readonly RadioButton deviceNav;
        private readonly RadioButton digitalNav;
        private readonly RadioButton aboutNav;
        private readonly Grid devicePage;
        private readonly Grid digitalPage;
        private readonly Grid aboutPage;
        private readonly TextBlock pageTitle;
        private readonly TextBlock pageSubtitle;
        private readonly Border connectionPill;
        private readonly TextBlock connectionPillText;
        private readonly Ellipse sideStatusDot;
        private readonly TextBlock sideStatusText;
        private readonly TextBlock deviceNameText;
        private readonly ComboBox rateCombo;
        private readonly ComboBox clockCombo;
        private readonly ComboBox spdifCombo;
        private readonly CheckBox softLimitCheck;
        private readonly TextBlock digitalHeroTitle;
        private readonly TextBlock digitalHeroSubtitle;
        private readonly Ellipse digitalHeroDot;
        private readonly TextBlock digitalRateText;
        private readonly TextBlock digitalLockText;
        private readonly TextBlock footerStatusText;

        public PanelController(Window w)
        {
            window = w;
            deviceNav = Find<RadioButton>("DeviceNav");
            digitalNav = Find<RadioButton>("DigitalNav");
            aboutNav = Find<RadioButton>("AboutNav");
            devicePage = Find<Grid>("DevicePage");
            digitalPage = Find<Grid>("DigitalPage");
            aboutPage = Find<Grid>("AboutPage");
            pageTitle = Find<TextBlock>("PageTitle");
            pageSubtitle = Find<TextBlock>("PageSubtitle");
            connectionPill = Find<Border>("ConnectionPill");
            connectionPillText = Find<TextBlock>("ConnectionPillText");
            sideStatusDot = Find<Ellipse>("SideStatusDot");
            sideStatusText = Find<TextBlock>("SideStatusText");
            deviceNameText = Find<TextBlock>("DeviceNameText");
            rateCombo = Find<ComboBox>("RateCombo");
            clockCombo = Find<ComboBox>("ClockCombo");
            spdifCombo = Find<ComboBox>("SpdifCombo");
            softLimitCheck = Find<CheckBox>("SoftLimitCheck");
            digitalHeroTitle = Find<TextBlock>("DigitalHeroTitle");
            digitalHeroSubtitle = Find<TextBlock>("DigitalHeroSubtitle");
            digitalHeroDot = Find<Ellipse>("DigitalHeroDot");
            digitalRateText = Find<TextBlock>("DigitalRateText");
            digitalLockText = Find<TextBlock>("DigitalLockText");
            footerStatusText = Find<TextBlock>("FooterStatusText");

            handle = Core.EmuPanel_Create();
            BuildFixedChoices();

            deviceNav.Checked += delegate { ShowPage("device"); };
            digitalNav.Checked += delegate { ShowPage("digital"); };
            aboutNav.Checked += delegate { ShowPage("about"); };
            Find<Button>("RefreshButton").Click += delegate { RefreshAll(true); };
            rateCombo.SelectionChanged += RateChanged;
            clockCombo.SelectionChanged += ClockChanged;
            spdifCombo.SelectionChanged += SpdifChanged;
            softLimitCheck.Click += SoftLimitChanged;
            window.Closed += delegate
            {
                timer.Stop();
                Core.EmuPanel_Destroy(handle);
            };

            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += delegate { PollStatus(); };
            timer.Start();
            RefreshAll(false);
        }

        private T Find<T>(string name) where T : class
        {
            T value = window.FindName(name) as T;
            if (value == null) throw new InvalidOperationException("Missing control: " + name);
            return value;
        }

        private static Brush Brush(string hex)
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        }

        private void BuildFixedChoices()
        {
            clockCombo.Items.Clear();
            ComboBoxItem internalClock = new ComboBoxItem();
            internalClock.Content = "内部时钟";
            internalClock.Tag = 0;
            clockCombo.Items.Add(internalClock);
            ComboBoxItem externalClock = new ComboBoxItem();
            externalClock.Content = "S/PDIF 外部时钟";
            externalClock.Tag = 1;
            clockCombo.Items.Add(externalClock);

            spdifCombo.Items.Clear();
            AddChoice(spdifCombo, "关闭", 0);
            AddChoice(spdifCombo, "S/PDIF", 1);
            AddChoice(spdifCombo, "AES/EBU", 2);
        }

        private static void AddChoice(ComboBox combo, string text, int value)
        {
            ComboBoxItem item = new ComboBoxItem();
            item.Content = text;
            item.Tag = value;
            combo.Items.Add(item);
        }

        private void ShowPage(string page)
        {
            devicePage.Visibility = page == "device" ? Visibility.Visible : Visibility.Collapsed;
            digitalPage.Visibility = page == "digital" ? Visibility.Visible : Visibility.Collapsed;
            aboutPage.Visibility = page == "about" ? Visibility.Visible : Visibility.Collapsed;
            if (page == "device")
            {
                pageTitle.Text = "设备与时钟";
                pageSubtitle.Text = "管理采样率、同步源、数字输出和硬件限制";
            }
            else if (page == "digital")
            {
                pageTitle.Text = "数字输入";
                pageSubtitle.Text = "查看 S/PDIF 输入锁定状态和接收采样率";
            }
            else
            {
                pageTitle.Text = "关于";
                pageSubtitle.Text = "驱动版本、运行模式和兼容设备";
            }
        }

        private void RefreshAll(bool announce)
        {
            loading = true;
            try
            {
                int open = Core.EmuPanel_Refresh(handle);
                UpdateConnection(open != 0);
                rateCombo.Items.Clear();
                if (open == 0)
                {
                    deviceNameText.Text = "未检测到可用设备";
                    rateCombo.IsEnabled = false;
                    clockCombo.IsEnabled = false;
                    spdifCombo.IsEnabled = false;
                    softLimitCheck.IsEnabled = false;
                    SetFooter("未检测到 E-MU USB 设备，请检查 USB 线和电源", ErrorColor);
                    return;
                }

                StringBuilder name = new StringBuilder(64);
                Core.EmuPanel_GetDeviceName(handle, name, name.Capacity);
                deviceNameText.Text = name.ToString();

                uint[] rates = new uint[8];
                int count = Core.EmuPanel_GetRates(handle, rates, rates.Length);
                for (int i = 0; i < count; i++)
                    rateCombo.Items.Add(new RateOption(rates[i]));

                EmuPanelStatus status;
                bool haveStatus = Core.EmuPanel_GetStatus(handle, out status) != 0;
                if (haveStatus)
                {
                    SelectRate(status.rate_valid != 0 ? status.current_rate : (count > 0 ? rates[0] : 0));
                    clockCombo.SelectedIndex = status.clock_valid != 0 ? Math.Max(0, Math.Min(1, status.clock_source)) : 0;
                    spdifCombo.SelectedIndex = status.spdif_valid != 0 ? Math.Max(0, Math.Min(2, status.spdif_format)) : 0;
                    softLimitCheck.IsChecked = status.soft_limit_valid != 0 && status.soft_limit != 0;
                    UpdateDigital(status);
                }

                rateCombo.IsEnabled = rateCombo.Items.Count > 0;
                clockCombo.IsEnabled = true;
                spdifCombo.IsEnabled = true;
                // Firmware may reject GET_CUR for this write-only option; the
                // SET_CUR control itself is valid, so keep the switch usable.
                softLimitCheck.IsEnabled = true;
            }
            finally
            {
                loading = false;
            }

            if (announce) SetFooter("设备状态已刷新", InfoColor);
            else SetFooter("已连接 · 所有设置立即写入设备", OkColor);
        }

        private void SelectRate(uint rate)
        {
            if (rate != 0)
            {
                foreach (object item in rateCombo.Items)
                {
                    RateOption option = item as RateOption;
                    if (option != null && option.Rate == rate)
                    {
                        rateCombo.SelectedItem = option;
                        return;
                    }
                }
            }
            if (rateCombo.Items.Count > 0) rateCombo.SelectedIndex = 0;
        }

        private void UpdateConnection(bool connected)
        {
            Brush color = Brush(connected ? "#22C55E" : ErrorColor);
            sideStatusDot.Fill = color;
            sideStatusText.Text = connected ? "设备已连接" : "设备离线";
            connectionPillText.Text = connected ? "已连接" : "未连接";
            connectionPill.Background = Brush(connected ? "#EAF8EF" : "#FDECEC");
            connectionPillText.Foreground = Brush(connected ? OkColor : ErrorColor);
        }

        private void SetFooter(string text, string color)
        {
            footerStatusText.Text = text;
            footerStatusText.Foreground = Brush(color);
        }

        private void RateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading) return;
            RateOption option = rateCombo.SelectedItem as RateOption;
            if (option == null) return;
            bool ok = Core.EmuPanel_SetRate(handle, option.Rate) != 0;
            SetFooter(ok ? "采样率已设置为 " + option.Text : "采样率设置失败", ok ? OkColor : ErrorColor);
            PollStatus();
        }

        private void ClockChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading) return;
            ComboBoxItem item = clockCombo.SelectedItem as ComboBoxItem;
            if (item == null) return;
            int source = (int)item.Tag;
            bool ok = Core.EmuPanel_SetClockSource(handle, source) != 0;
            SetFooter(ok ? "同步源已切换为 " + item.Content : "同步源切换失败", ok ? OkColor : ErrorColor);
            PollStatus();
        }

        private void SpdifChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading) return;
            ComboBoxItem item = spdifCombo.SelectedItem as ComboBoxItem;
            if (item == null) return;
            int format = (int)item.Tag;
            bool ok = Core.EmuPanel_SetSpdifFormat(handle, format) != 0;
            SetFooter(ok ? "S/PDIF 输出已设置为 " + item.Content : "S/PDIF 输出设置失败", ok ? OkColor : ErrorColor);
            PollStatus();
        }

        private void SoftLimitChanged(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            bool on = softLimitCheck.IsChecked == true;
            bool ok = Core.EmuPanel_SetSoftLimit(handle, on ? 1 : 0) != 0;
            SetFooter(ok ? (on ? "Soft Limiter 已启用" : "Soft Limiter 已关闭") : "Soft Limiter 设置失败",
                      ok ? OkColor : ErrorColor);
        }

        private void PollStatus()
        {
            if (Core.EmuPanel_IsOpen(handle) == 0)
            {
                UpdateConnection(false);
                return;
            }
            EmuPanelStatus status;
            if (Core.EmuPanel_GetStatus(handle, out status) == 0) return;
            UpdateDigital(status);
        }

        private void UpdateDigital(EmuPanelStatus status)
        {
            if (status.digital_lock_valid == 0)
            {
                digitalHeroTitle.Text = "状态读取不可用";
                digitalHeroSubtitle.Text = "当前设备固件不提供数字输入状态的 GET 请求";
                digitalHeroDot.Fill = Brush(WarnColor);
                digitalRateText.Text = "—";
                digitalLockText.Text = "不可用";
                digitalLockText.Foreground = Brush(WarnColor);
                return;
            }
            bool locked = status.digital_locked != 0;
            digitalHeroTitle.Text = locked ? "数字信号已锁定" : "等待数字信号";
            digitalHeroSubtitle.Text = locked ? "设备已与数字输入时钟同步，可安全使用外部同步" :
                                                   "连接同轴或光纤信号源后，状态会自动刷新";
            digitalHeroDot.Fill = Brush(locked ? "#22C55E" : "#94A3B8");
            digitalRateText.Text = status.digital_rate_valid != 0 && status.digital_rate != 0 ?
                                   String.Format("{0:N0} Hz", status.digital_rate) : "—";
            digitalLockText.Text = locked ? "已锁定" : "未锁定";
            digitalLockText.Foreground = Brush(locked ? OkColor : MutedColor);
        }
    }

    public static class Program
    {
        private const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='E-MU 0404 USB 控制面板 - openEMUdriver'
        Width='1080' Height='720' MinWidth='980' MinHeight='680'
        WindowStartupLocation='CenterScreen'
        Background='#F3F6FA' FontFamily='Microsoft YaHei UI' FontSize='14'>
  <Window.Resources>
    <Style x:Key='NavStyle' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='#AFC0DA'/>
      <Setter Property='FontSize' Value='15'/>
      <Setter Property='Margin' Value='0,5,0,0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='RadioButton'>
            <Border x:Name='NavBg' Background='Transparent' CornerRadius='10' Padding='14,11'>
              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width='5'/>
                  <ColumnDefinition Width='*'/>
                </Grid.ColumnDefinitions>
                <Border x:Name='NavBar' Width='3' Height='18' CornerRadius='2'
                        Background='Transparent' HorizontalAlignment='Left'/>
                <ContentPresenter Grid.Column='1' Margin='10,0,0,0' VerticalAlignment='Center'/>
              </Grid>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='NavBg' Property='Background' Value='#20324F'/>
                <Setter Property='Foreground' Value='#E7EFFB'/>
              </Trigger>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='NavBg' Property='Background' Value='#29446F'/>
                <Setter TargetName='NavBar' Property='Background' Value='#60A5FA'/>
                <Setter Property='Foreground' Value='White'/>
                <Setter Property='FontWeight' Value='SemiBold'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='PrimaryButton' TargetType='Button'>
      <Setter Property='Background' Value='#2563EB'/>
      <Setter Property='Foreground' Value='White'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
      <Setter Property='Padding' Value='18,9'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='BtnBg' Background='{TemplateBinding Background}' CornerRadius='10'
                    Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='BtnBg' Property='Background' Value='#1D4ED8'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='BtnBg' Property='Background' Value='#1E40AF'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='CardStyle' TargetType='Border'>
      <Setter Property='Background' Value='White'/>
      <Setter Property='BorderBrush' Value='#E2E8F0'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='CornerRadius' Value='16'/>
      <Setter Property='Padding' Value='24'/>
      <Setter Property='Margin' Value='0,0,0,16'/>
      <Setter Property='Effect'>
        <Setter.Value>
          <DropShadowEffect BlurRadius='20' ShadowDepth='4' Opacity='0.10' Color='#64748B'/>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key='CardTitle' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='17'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
      <Setter Property='Foreground' Value='#0F172A'/>
    </Style>
    <Style x:Key='Caption' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='12.5'/>
      <Setter Property='Foreground' Value='#64748B'/>
      <Setter Property='TextWrapping' Value='Wrap'/>
      <Setter Property='LineHeight' Value='20'/>
    </Style>
    <Style TargetType='ComboBox'>
      <Setter Property='Height' Value='40'/>
      <Setter Property='MinWidth' Value='220'/>
      <Setter Property='Padding' Value='10,6'/>
      <Setter Property='FontSize' Value='14'/>
      <Setter Property='Background' Value='White'/>
      <Setter Property='BorderBrush' Value='#CBD5E1'/>
      <Setter Property='VerticalContentAlignment' Value='Center'/>
    </Style>
    <Style TargetType='CheckBox'>
      <Setter Property='FontSize' Value='14'/>
      <Setter Property='Foreground' Value='#1E293B'/>
    </Style>
  </Window.Resources>
  <Grid>
    <Grid.ColumnDefinitions>
      <ColumnDefinition Width='230'/>
      <ColumnDefinition Width='*'/>
    </Grid.ColumnDefinitions>

    <Border Grid.Column='0' Background='#16233B'>
      <Grid Margin='22,26,22,22'>
        <Grid.RowDefinitions>
          <RowDefinition Height='Auto'/>
          <RowDefinition Height='Auto'/>
          <RowDefinition Height='*'/>
          <RowDefinition Height='Auto'/>
        </Grid.RowDefinitions>
        <StackPanel Orientation='Horizontal'>
          <Border Width='46' Height='46' CornerRadius='13' Background='#2E7BF6'>
            <TextBlock Text='E' Foreground='White' FontSize='24' FontWeight='Bold'
                       HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <StackPanel Margin='13,1,0,0'>
            <TextBlock Text='E-MU' Foreground='White' FontSize='18' FontWeight='SemiBold'/>
            <TextBlock Text='0404 USB' Foreground='#9FB4D2' FontSize='12.5' Margin='0,2,0,0'/>
          </StackPanel>
        </StackPanel>

        <StackPanel Grid.Row='1' Margin='0,34,0,0'>
          <TextBlock Text='控制面板' Foreground='#7189AC' FontSize='11.5' FontWeight='SemiBold'
                     Margin='14,0,0,7'/>
          <RadioButton x:Name='DeviceNav' GroupName='Nav' Style='{StaticResource NavStyle}'
                       Content='设备与时钟' IsChecked='True'/>
          <RadioButton x:Name='DigitalNav' GroupName='Nav' Style='{StaticResource NavStyle}'
                       Content='数字输入'/>
          <RadioButton x:Name='AboutNav' GroupName='Nav' Style='{StaticResource NavStyle}'
                       Content='关于'/>
        </StackPanel>

        <Border Grid.Row='3' Background='#20324F' CornerRadius='12' Padding='14'>
          <StackPanel>
            <StackPanel Orientation='Horizontal'>
              <Ellipse x:Name='SideStatusDot' Width='9' Height='9' Fill='#94A3B8'
                       VerticalAlignment='Center'/>
              <TextBlock x:Name='SideStatusText' Text='正在检测设备' Foreground='#E7EFFB'
                         FontWeight='SemiBold' Margin='9,0,0,0'/>
            </StackPanel>
            <TextBlock Text='Microsoft WinUSB · 普通模式' Foreground='#8FA8CA' FontSize='11.5'
                       Margin='0,7,0,0'/>
          </StackPanel>
        </Border>
      </Grid>
    </Border>

    <Grid Grid.Column='1' Margin='34,25,34,16'>
      <Grid.RowDefinitions>
        <RowDefinition Height='Auto'/>
        <RowDefinition Height='*'/>
        <RowDefinition Height='Auto'/>
      </Grid.RowDefinitions>

      <Grid Grid.Row='0' Margin='0,0,0,20'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <StackPanel>
          <TextBlock x:Name='PageTitle' Text='设备与时钟' FontSize='28' FontWeight='SemiBold'
                     Foreground='#0F172A'/>
          <TextBlock x:Name='PageSubtitle' Text='管理采样率、同步源、数字输出和硬件限制'
                     Margin='0,5,0,0' Foreground='#64748B' FontSize='13.5'/>
        </StackPanel>
        <Border x:Name='ConnectionPill' Grid.Column='1' CornerRadius='16' Padding='14,7'
                Margin='0,3,12,0' Background='#EEF2F7'>
          <TextBlock x:Name='ConnectionPillText' Text='正在连接' Foreground='#64748B'
                     FontSize='12.5' FontWeight='SemiBold'/>
        </Border>
        <Button x:Name='RefreshButton' Grid.Column='2' Style='{StaticResource PrimaryButton}'
                Content='刷新设备' Margin='0,3,0,0'/>
      </Grid>

      <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
        <Grid>
          <Grid x:Name='DevicePage'>
            <StackPanel>
              <Border Style='{StaticResource CardStyle}'>
                <Grid>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width='*'/>
                    <ColumnDefinition Width='Auto'/>
                  </Grid.ColumnDefinitions>
                  <StackPanel>
                    <TextBlock Text='音频设备' Style='{StaticResource CardTitle}'/>
                    <TextBlock x:Name='DeviceNameText' Text='正在搜索设备…' FontSize='22'
                               FontWeight='SemiBold' Foreground='#2563EB' Margin='0,12,0,0'/>
                    <TextBlock Text='Windows 11 · Microsoft WinUSB · 标准签名策略，无需测试模式'
                               Style='{StaticResource Caption}' Margin='0,7,0,0'/>
                  </StackPanel>
                  <Border Grid.Column='1' Width='74' Height='74' CornerRadius='20'
                          Background='#EEF5FF' VerticalAlignment='Center'>
                    <TextBlock Text='EMU' Foreground='#2563EB' FontSize='19' FontWeight='Bold'
                               HorizontalAlignment='Center' VerticalAlignment='Center'/>
                  </Border>
                </Grid>
              </Border>

              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width='*'/>
                  <ColumnDefinition Width='16'/>
                  <ColumnDefinition Width='*'/>
                </Grid.ColumnDefinitions>
                <Border Grid.Column='0' Style='{StaticResource CardStyle}'>
                  <StackPanel>
                    <TextBlock Text='采样率' Style='{StaticResource CardTitle}'/>
                    <ComboBox x:Name='RateCombo' Margin='0,13,0,0'/>
                    <TextBlock Text='修改设备主时钟采样率；正在通话的 ASIO 程序需先停止。'
                               Style='{StaticResource Caption}' Margin='0,11,0,0'/>
                  </StackPanel>
                </Border>
                <Border Grid.Column='2' Style='{StaticResource CardStyle}'>
                  <StackPanel>
                    <TextBlock Text='同步源' Style='{StaticResource CardTitle}'/>
                    <ComboBox x:Name='ClockCombo' Margin='0,13,0,0'/>
                    <TextBlock Text='内部晶振或由 S/PDIF 输入时钟驱动设备。'
                               Style='{StaticResource Caption}' Margin='0,11,0,0'/>
                  </StackPanel>
                </Border>
              </Grid>

              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width='*'/>
                  <ColumnDefinition Width='16'/>
                  <ColumnDefinition Width='*'/>
                </Grid.ColumnDefinitions>
                <Border Grid.Column='0' Style='{StaticResource CardStyle}'>
                  <StackPanel>
                    <TextBlock Text='S/PDIF 输出格式' Style='{StaticResource CardTitle}'/>
                    <ComboBox x:Name='SpdifCombo' Margin='0,13,0,0'/>
                    <TextBlock Text='选择同轴/数字输出的协议格式；关闭后不输出数字音频。'
                               Style='{StaticResource Caption}' Margin='0,11,0,0'/>
                  </StackPanel>
                </Border>
                <Border Grid.Column='2' Style='{StaticResource CardStyle}'>
                  <StackPanel>
                    <TextBlock Text='设备选项' Style='{StaticResource CardTitle}'/>
                    <CheckBox x:Name='SoftLimitCheck' Content='启用 Soft Limiter 防削波限制'
                              Margin='0,17,0,0'/>
                    <TextBlock Text='限制模拟输出峰值，避免强信号造成数字削波。'
                               Style='{StaticResource Caption}' Margin='0,11,0,0'/>
                  </StackPanel>
                </Border>
              </Grid>
            </StackPanel>
          </Grid>

          <Grid x:Name='DigitalPage' Visibility='Collapsed'>
            <StackPanel>
              <Border Style='{StaticResource CardStyle}'>
                <Grid>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width='Auto'/>
                    <ColumnDefinition Width='*'/>
                  </Grid.ColumnDefinitions>
                  <Border Width='74' Height='74' CornerRadius='37' Background='#F1F5F9'
                          VerticalAlignment='Center'>
                    <Ellipse x:Name='DigitalHeroDot' Width='22' Height='22' Fill='#94A3B8'
                             HorizontalAlignment='Center' VerticalAlignment='Center'/>
                  </Border>
                  <StackPanel Grid.Column='1' Margin='22,0,0,0' VerticalAlignment='Center'>
                    <TextBlock x:Name='DigitalHeroTitle' Text='等待数字信号' FontSize='23'
                               FontWeight='SemiBold' Foreground='#0F172A'/>
                    <TextBlock x:Name='DigitalHeroSubtitle' Text='连接信号源后状态会自动刷新'
                               Style='{StaticResource Caption}' Margin='0,7,0,0'/>
                  </StackPanel>
                </Grid>
              </Border>

              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width='*'/>
                  <ColumnDefinition Width='16'/>
                  <ColumnDefinition Width='*'/>
                </Grid.ColumnDefinitions>
                <Border Grid.Column='0' Style='{StaticResource CardStyle}'>
                  <StackPanel>
                    <TextBlock Text='接收采样率' Foreground='#64748B' FontSize='13'/>
                    <TextBlock x:Name='DigitalRateText' Text='—' FontSize='26' FontWeight='SemiBold'
                               Foreground='#0F172A' Margin='0,10,0,0'/>
                  </StackPanel>
                </Border>
                <Border Grid.Column='2' Style='{StaticResource CardStyle}'>
                  <StackPanel>
                    <TextBlock Text='锁相状态' Foreground='#64748B' FontSize='13'/>
                    <TextBlock x:Name='DigitalLockText' Text='未锁定' FontSize='26' FontWeight='SemiBold'
                               Foreground='#64748B' Margin='0,10,0,0'/>
                  </StackPanel>
                </Border>
              </Grid>

              <Border Style='{StaticResource CardStyle}'>
                <StackPanel>
                  <TextBlock Text='固件说明' Style='{StaticResource CardTitle}'/>
                  <TextBlock Text='部分 E-MU 固件版本不提供数字输入锁定/速率的 GET 请求。此时面板会显示“状态读取不可用”，但不影响音频流和同步源设置。'
                             Style='{StaticResource Caption}' Margin='0,12,0,0'/>
                </StackPanel>
              </Border>
            </StackPanel>
          </Grid>

          <Grid x:Name='AboutPage' Visibility='Collapsed'>
            <StackPanel>
              <Border Style='{StaticResource CardStyle}'>
                <Grid>
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width='*'/>
                    <ColumnDefinition Width='Auto'/>
                  </Grid.ColumnDefinitions>
                  <StackPanel>
                    <TextBlock Text='openEMUdriver 控制面板' FontSize='22' FontWeight='SemiBold'
                               Foreground='#0F172A'/>
                    <TextBlock Text='E-MU USB Audio · Windows 11 原生 WPF 界面'
                               Style='{StaticResource Caption}' Margin='0,7,0,0'/>
                  </StackPanel>
                  <Border Grid.Column='1' Background='#EEF5FF' CornerRadius='14' Padding='14,8'
                          VerticalAlignment='Center'>
                    <TextBlock Text='稳定修复版 r3' Foreground='#2563EB' FontWeight='SemiBold'/>
                  </Border>
                </Grid>
              </Border>

              <Border Style='{StaticResource CardStyle}'>
                <StackPanel>
                  <TextBlock Text='运行模式' Style='{StaticResource CardTitle}'/>
                  <TextBlock Text='✓  仅使用 Microsoft 自带 WinUSB.sys，不安装自写内核驱动' Foreground='#334155' Margin='0,15,0,0'/>
                  <TextBlock Text='✓  完全关闭测试签名，Windows 启动配置保持普通模式' Foreground='#334155' Margin='0,10,0,0'/>
                  <TextBlock Text='✓  64 位 ASIO 2.0，支持 44.1–192 kHz 与四通道输入/输出' Foreground='#334155' Margin='0,10,0,0'/>
                </StackPanel>
              </Border>

              <Border Style='{StaticResource CardStyle}'>
                <StackPanel>
                  <TextBlock Text='兼容设备' Style='{StaticResource CardTitle}'/>
                  <TextBlock Text='E-MU 0202 USB · E-MU 0404 USB · E-MU Tracker Pre USB · E-MU 0204 USB'
                             Foreground='#334155' FontSize='14' Margin='0,13,0,0'/>
                  <TextBlock Text='本面板直接通过 WinUSB 控制 Extension Unit，不依赖旧的 WDM/KS 或测试签名驱动。'
                             Style='{StaticResource Caption}' Margin='0,9,0,0'/>
                </StackPanel>
              </Border>
            </StackPanel>
          </Grid>
        </Grid>
      </ScrollViewer>

      <Grid Grid.Row='2' Margin='0,12,0,0'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <TextBlock x:Name='FooterStatusText' Text='正在初始化…' Foreground='#64748B' FontSize='12.5'/>
        <TextBlock Grid.Column='1' Text='openEMUdriver v1 · Microsoft WinUSB'
                   Foreground='#94A3B8' FontSize='12.5'/>
      </Grid>
    </Grid>
  </Grid>
</Window>";

        [STAThread]
        public static void Main()
        {
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            Window window = (Window)XamlReader.Parse(Xaml);
            new PanelController(window);
            app.Run(window);
        }
    }
}
