using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Speech.Recognition;
using System.Globalization;

namespace HoloDesk;

sealed partial class Scene
{
    public bool Previewing => preview != null;
    public void SwipeMedia(int direction) => Browse(direction);
    public Point Assist(Point p, out string? label)
    {
        label=null;
        if (!IsVisible)
        {
            var pixel = new Point(p.X*dpi,p.Y*dpi);
            if (!DesktopInput.DesktopAt(pixel)) return p;
            var item = cached.MinBy(i => (Center(i.Bounds)-pixel).Length);
            if (item == null) return p;
            var target = Center(item.Bounds);
            if ((target-pixel).Length > Math.Min(46*dpi,item.Bounds.Width*.5+10*dpi) || !DesktopInput.DesktopAt(target)) return p;
            label = "已吸附";
            return new Point(target.X/dpi,target.Y/dpi);
        }
        if (progress<.96 || returning) return p;
        var local = new Point(p.X-Left,p.Y-Top);
        Point Global(Point q) => new(q.X+Left,q.Y+Top);
        foreach (var group in new[] { bar,filters })
        {
            if (!group.IsVisible) continue;
            foreach (Button b in group.Children)
            {
                if (b.Content is "关闭…" or "确认关闭" or "语音搜索") continue;
                var box=b.TransformToAncestor(root).TransformBounds(new Rect(b.RenderSize));
                var center=Center(box);
                if (Math.Abs(center.X-local.X)>box.Width/2 || Math.Abs(center.Y-local.Y)>box.Height/2+8) continue;
                label=b.Content.ToString(); return Global(center);
            }
        }
        if (!FilePanel || ButtonAt(local)!=null || (search.IsVisible && new Rect(search.RenderSize).Contains(root.TranslatePoint(local,search)))) return p;
        var tile = At(local) ?? tiles.Where(t => t.Rank>=0).MinBy(t => (Center(t.Box)-local).Length);
        if (tile == null) return p;
        var to = Center(tile.Box);
        if ((to-local).Length>Math.Clamp(tile.Box.Width*.5+10,20,46) || At(to)!=tile) return p;
        label="已吸附"; return Global(to);
    }
    static Point Center(Rect r) => new(r.X+r.Width/2,r.Y+r.Height/2);

    SpeechRecognitionEngine? speech;
    readonly DispatcherTimer voiceTimeout = new() { Interval=TimeSpan.FromSeconds(8) };
    long noticeUntil;
    static RecognizerInfo? Recognizer()
    {
        var engines=SpeechRecognitionEngine.InstalledRecognizers();
        return engines.FirstOrDefault(r=>r.Culture.Name=="zh-CN") ??
            engines.FirstOrDefault(r=>r.Culture.Equals(CultureInfo.CurrentUICulture)) ?? engines.FirstOrDefault();
    }
    static string Query(string words) => words.Trim().TrimEnd('。','，','？','！','.',',','?','!');
    internal static void SpeechCheck(string output)
    {
        var engine=Recognizer() ?? throw new InvalidOperationException("No offline speech engine");
        using var audio=new System.IO.MemoryStream();
        using (var synth=new System.Speech.Synthesis.SpeechSynthesizer())
        {
            var voice=synth.GetInstalledVoices().First(v=>v.Enabled && v.VoiceInfo.Culture.Equals(engine.Culture));
            synth.SelectVoice(voice.VoiceInfo.Name);
            synth.SetOutputToWaveStream(audio);
            synth.Speak(engine.Culture.Name.StartsWith("zh") ? "工作计划" : "project report");
            synth.SetOutputToNull();
        }
        audio.Position=0;
        using var session=new SpeechRecognitionEngine(engine);
        session.LoadGrammar(new DictationGrammar());
        session.SetInputToWaveStream(audio);
        var result=session.Recognize(TimeSpan.FromSeconds(6));
        if (result==null) throw new InvalidOperationException("No recognition result");
        System.IO.File.WriteAllText(output,engine.Culture.Name+" "+Query(result.Text));
    }
    void VoiceNotice(string message)
    {
        info.Text=message; noticeUntil=Environment.TickCount64+4000;
    }
    void VoiceSearch()
    {
        if (speech != null) { StopVoice(); return; }
        if (!FilePanel) return;
        try
        {
            var engine=Recognizer();
            if (engine==null) { VoiceNotice("未找到本机语音识别器，请在 Windows 语言设置中安装语音包"); return; }
            var session=speech=new SpeechRecognitionEngine(engine);
            session.LoadGrammar(new DictationGrammar());
            session.InitialSilenceTimeout=TimeSpan.FromSeconds(6);
            session.RecognizeCompleted += (_,e) => Dispatcher.InvokeAsync(() =>
            {
                if (speech!=session) return;
                var words=e.Error==null && !e.Cancelled && e.Result!=null ? Query(e.Result.Text) : "";
                StopVoice();
                if (!FilePanel) return;
                if (words.Length==0) { VoiceNotice("没有听清，请再试一次或使用文字搜索"); return; }
                ApplyQuery(words);
            });
            session.SetInputToDefaultAudioDevice();
            voiceTimeout.Tick+=VoiceExpired;
            voiceTimeout.Start();
            Tools();
            info.Text=$"麦克风已开启  ·  {engine.Culture.NativeName}  ·  请说文件名  ·  最多 8 秒";
            session.RecognizeAsync(RecognizeMode.Single);
        }
        catch (Exception) { StopVoice(); VoiceNotice("语音搜索不可用，请检查麦克风权限、音频设备及 Windows 语音包"); }
    }
    void ApplyQuery(string words)
    {
        noticeUntil=0; Search(); search.Text=words; search.SelectAll(); info.Text=Summary();
    }
    void VoiceExpired(object? sender,EventArgs e) { StopVoice(); VoiceNotice("语音搜索已超时，麦克风已关闭"); }
    public void StopVoice()
    {
        var session=speech;
        if (session==null) return;
        speech=null;
        voiceTimeout.Stop(); voiceTimeout.Tick-=VoiceExpired;
        try { session.RecognizeAsyncCancel(); } catch (InvalidOperationException) { }
        session.Dispose();
        if (IsVisible && !closing) { Tools(); info.Text=Summary(); }
    }
}
