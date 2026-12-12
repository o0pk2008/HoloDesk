using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Diagnostics;
using System.Threading;
using Forms = System.Windows.Forms;
namespace HoloDesk;
static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            MessageBox.Show("此版本需要 Windows 10 版本 2004 或更新的 64 位系统。请先更新 Windows。", "HoloDesk");
            return 1;
        }
        if (args.Contains("--speech-test"))
        {
            try { Scene.SpeechCheck(args.Last()); return 0; }
            catch (Exception error) { File.WriteAllText(args.Last(),error.ToString()); return 1; }
        }
        if (args.Contains("--probe"))
        {
            var files = Shell.Icons();
            File.WriteAllText(args.Last(), $"icons={files.Count} mapped={files.Count(i => i.Path != null)} textures={files.Count(i => i.Icon != null)} origins={files.Select(i => i.Bounds.Location).Distinct().Count()} windows={Shell.Windows().Count}");
            var working = new Rect(0, 0, SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
            for (int i = 0; i < files.Count; i++)
            {
                var target = PanelLayout.Cell(working.Size,i,files.Count,false,files[i].Bounds.Size);
                if (!working.Contains(target)) return 3;
            }
            return 0;
        }
        var guideTest = args.Contains("--guide-test");
        var test = args.Contains("--smoke") || guideTest;
        using var mutex = new Mutex(true, test ? null : "Local\\HoloDesk.Native.Desktop", out var acquired);
        if (!acquired) { MessageBox.Show("HoloDesk 已在运行。请右键任务栏通知区域的 H 图标，选择「使用指南与设置」。", "HoloDesk"); return 0; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var scene = new Scene(test);
        using var sensor = new Sensor(scene);
        using var art = Application.GetResourceStream(new Uri("HoloDesk.ico", UriKind.Relative)).Stream;
        using var badge = new System.Drawing.Icon(art, Forms.SystemInformation.SmallIconSize);
        if (test)
        {
            app.Startup += async (_, _) =>
            {
                try
                {
                    if (guideTest)
                    {
                        var folder = Path.GetFullPath(args.Last());
                        Directory.CreateDirectory(folder);
                        var guide = new Welcome(scene, sensor, Path.Combine(folder, "test-options.json"), p => scene.Options = p) { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
                        guide.Show(); await guide.Verify(folder);
                        new Practice(sensor, true).Verify(folder);
                        scene.VerifyGallery(folder);
                    }
                    else await scene.Smoke(sensor);
                    app.Shutdown(0);
                }
                catch (Exception e) { File.WriteAllText(guideTest ? Path.Combine(args.Last(), "guide-error.txt") : args.Last(), e.ToString()); app.Shutdown(1); }
            };
            return app.Run();
        }
        var saved = Preferences.Load(Preferences.FileName);
        scene.Options = saved ?? new Preferences();
        using var tray = new Forms.NotifyIcon { Text = "HoloDesk · 手势鼠标", Icon = badge, Visible = true };
        scene.Notice = text => tray.ShowBalloonTip(3000, "HoloDesk", text, Forms.ToolTipIcon.Info);
        var menu = tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        menu.Items.Add("文件搜索    Ctrl + Alt + 空格", null, (_, _) => scene.Toggle(false));
        menu.Items.Add("展开窗口    Ctrl + Alt + W", null, (_, _) => scene.Toggle(true));
        menu.Items.Add(new Forms.ToolStripSeparator());

        async void StartSensor(bool control)
        {
            try { await sensor.Start(control); }
            catch (Exception e) { MessageBox.Show(e.Message, "HoloDesk · 无法启动手势实验室"); }
        }
        Practice? practice = null;
        void Teach()
        {
            if (practice != null) { practice.Activate(); return; }
            sensor.Stop();
            practice = new Practice(sensor);
            practice.Closed += (_, _) => practice = null;
            practice.Show(); practice.Activate();
        }
        Welcome? guide = null;
        void Settings()
        {
            if (guide != null) { guide.Activate(); return; }
            bool first = saved == null;
            bool completed = false;
            guide = new Welcome(scene, sensor, Preferences.FileName, p =>
            {
                scene.Options = saved = p;
                completed = true;
            });
            guide.Closed += (_, _) => { guide = null; if (first && completed) Teach(); };
            guide.Show(); guide.Activate();
        }
        menu.Items.Add("使用指南与设置", null, (_, _) => Settings());
        menu.Items.Add("重新跟练基础操作", null, (_, _) => Teach());
        menu.Items.Add("手势实验室 · 录入与测试", null, (_, _) => StartSensor(false));
        menu.Items.Add("开启手势鼠标  ·  使用摄像头", null, (_, _) => StartSensor(true));
        var pauseItem = menu.Items.Add("暂停手势", null, (_, _) => sensor.TogglePause());
        menu.Opening += (_, _) =>
        {
            pauseItem.Text = sensor.Suspended ? "恢复手势    Ctrl + Alt + P" : "暂停手势（保留摄像头）    Ctrl + Alt + P";
            pauseItem.Enabled = sensor.Running && sensor.Lesson == null;
        };
        menu.Items.Add("摄像头与隐私", null, (_, _) => MessageBox.Show(
            "摄像头用于本机手势识别和预览。暂停及低功耗时仍开启。仅选择「语音搜索」后才会使用麦克风，最多 8 秒。音频与画面均不保存、不上传。\n\n主动录入的手势特征、名称与偏好保存在本机。可在手势实验室删除模板。\n\n按 Ctrl + Alt + G 或选择「停止手势」关闭采集。", "HoloDesk · 摄像头与隐私"));
        menu.Items.Add("停止手势    Ctrl + Alt + G", null, (_, _) => sensor.Stop());
        menu.Items.Add("退出 HoloDesk", null, (_, _) => app.Shutdown());
        tray.DoubleClick += (_, _) => scene.Toggle(scene.Options.WindowsFirst);
        scene.Closed += (_, _) => app.Shutdown();
        app.Startup += (_, _) =>
        {
            if (args.Contains("--lab") || scene.Options.OpenLab) StartSensor(false);
            if (saved == null || args.Contains("--settings")) Settings();
            if (!scene.Hotkeys) scene.Notice("部分快捷键已占用，请使用托盘菜单");
        };
        return app.Run();
    }
}
