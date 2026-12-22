using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using JWCEssentials.net.Binding;
using SkiaSharp;

namespace CrystalUIShowcase;

/// <summary>An independent consumer: the library knows nothing about WaveSettings.</summary>
internal sealed record WaveSettings(float Amplitude, float Period, bool Symmetric);

internal sealed class ParameterShowcase : IDisposable, ICrystalInvalidation
{
    private readonly Parameter<float> scalar = new("scalar", new("Scalar", "Unrestricted finite value", 1.5f,
        validate: v => float.IsFinite(v) ? null : "Enter a finite scalar."));
    private readonly Parameter<WaveSettings> wave = new("wave", new("Wave", "Immutable wave settings",
        new(.5f, 1, true), validate: v => float.IsFinite(v.Amplitude) && v.Period > 0 ? null : "Invalid wave."));
    private readonly ICrystalParameterEditor[] editors;
    private readonly CrystalText updateText;
    private readonly CrystalButton update;
    private readonly AnsiSkiaRenderer renderer;
    private RectangleF area;
    internal CrystalLayoutHost Host { get; }

    internal ParameterShowcase(AnsiSkiaRenderer renderer, CrystalPanelServices services)
    {
        this.renderer = renderer;
        var options = new CrystalParameterEditorOptions(() =>
        {
            var field = new CrystalTextEditor(RectangleF.Empty, renderer) { Padding = new(5, 2), WriteClipboardText = services.WriteClipboard };
            field.RequestClipboardText = () => { if (services.ReadClipboard?.Invoke() is { } text && field.IsFocused) field.Paste(text); };
            return field;
        }, renderer);
        var catalog = new CrystalParameterEditors(options);
        catalog.Register<float>(p => new CrystalTextParameterEditor(p, options, step: .1), "stepper");
        catalog.Register<float>(p => new CrystalSliderParameterEditor(p, 0, 1), "slider");
        catalog.Register<WaveSettings>(p => new WaveEditor(p, renderer));
        ICrystalParameterEditorSource source = catalog;
        editors = [new CrystalTextParameterEditor(scalar, options), source.Create(scalar, "stepper"),
            source.Create(scalar, "slider"), source.Create(wave)];
        updateText = new("Set 1.5 externally", renderer);
        update = new(updateText);
        update.Activated += _ => scalar.Value = 1.5f;
        var notes = new LayoutParticipant((o,s,_) => [new(o,s,"Editor information")],
            (p,at) => area = new(at.X,at.Y,p.Size.Width,p.Size.Height));
        Host = new(new LayoutParticipant((o,s,orientation) =>
        {
            var slots = new List<LayoutSlot>();
            float left = s.Width >= 760 ? s.Width * .56f : s.Width;
            Add(notes, 0, 0, s.Width, s.Height);
            for (int i = 0; i < 3; i++) Add(editors[i].Host.Layout, 12, 45 + 57*i, left - 24, 32);
            Add(update.Layout, 12, 222, Math.Min(195,left - 24), 34);
            Add(editors[3].Host.Layout, 12, 330, left - 24, s.Width >= 760 ? Math.Max(0,s.Height-345) : Math.Max(0,Math.Min(160,s.Height-345)));
            return [new(o,s,"Parameter presentations",orientation,slots)];
            void Add(ILayoutParticipant p,float x,float y,float w,float h)
            {
                if(w>0 && h>0 && y+h<=s.Height && p.Suggest((w,h)).FirstOrDefault() is {} plan) slots.Add(new(plan,(x,y)));
            }
        }, Arrange)) { Background = new SKColor(21,28,38) };
        Host.Bind(notes, Draw, null, this);
        foreach (var e in editors) { Host.Bind(e.Host); e.ValidationChanged += Redraw; }
        Host.Bind(update);
        scalar.ValueChanged += Observed; wave.ValueChanged += Observed;
    }

    private void Observed(IParameter _) => Redraw();
    public event Action? RedrawRequested;
    public event Action? LayoutChanged { add { } remove { } }
    private void Redraw() => RedrawRequested?.Invoke();
    private void Draw(SKCanvas canvas)
    {
        float x = area.X + 12, y = area.Y, right = area.Width >= 760 ? area.X + area.Width*.56f + 12 : x;
        Text(canvas,"One authoritative scalar",x,y+22,20);
        Text(canvas,"Explicit numeric text",x,y+40);
        Text(canvas,"Named stepper",x,y+97);
        Text(canvas,"Named slider (open)",x,y+154);
        Text(canvas,$"Committed: {scalar.Value:G}",x,y+280,18);
        Text(canvas,"Immutable wave settings",x,y+318,20);
        float infoY = area.Width >= 760 ? y : y+505;
        Text(canvas,"ICrystalParameterEditor · CrystalSkia.net",right,infoY+24,16);
        string[] lines = ["Parameter<T> owns the committed value.", "Each editor owns its draft and presentation.",
            "Try an incomplete '-' then edit another field.", "External changes replace uncommitted drafts.",
            "Type 2.5 to see the open slider projection.", "Synchronization never writes to the parameter.",
            "Local catalog: default or named registrations.", "Explicit construction needs no catalog.",
            "The wave record is defined by this Showcase.", "Each gesture proposes one complete record.",
            "See docs/CrystalParameterEditors.md."];
        for (int i=0;i<lines.Length;i++) Text(canvas,lines[i],right,infoY+52+i*21);
        for (int i=0;i<3;i++)
            if (editors[i].ValidationError is {} error) Text(canvas,error,right,infoY+308+i*20,13,SKColors.Orange);
        Text(canvas,$"Wave: {wave.Value.Amplitude:G}, {wave.Value.Period:G}, symmetric {wave.Value.Symmetric}",
            right,infoY+395);
    }
    private void Text(SKCanvas canvas,string text,float x,float y,float size=14,SKColor? color=null)
    {
        using var font = new SKFont(renderer.GetTypeface(renderer.FontFamily),size);
        using var paint = new SKPaint { Color=color??new SKColor(210,230,240),IsAntialias=true };
        canvas.DrawText(text,x,y,font,paint);
    }
    internal static void Arrange(LayoutProposition plan,(float X,float Y) at)
    {
        foreach(var s in plan.Children) s.Proposition.Participant.Arrange(s.Proposition,(at.X+s.Offset.X,at.Y+s.Offset.Y));
    }
    public void Dispose()
    {
        scalar.ValueChanged -= Observed; wave.ValueChanged -= Observed;
        Host.Dispose();
        foreach(var e in editors) { e.ValidationChanged -= Redraw; e.Dispose(); }
        update.Dispose(); updateText.Dispose();
    }

    private sealed class WaveEditor : CrystalParameterEditor
    {
        private readonly Parameter<WaveSettings> wave;
        private readonly CrystalSlider amplitude, period;
        private readonly CrystalButton symmetry;
        private readonly CrystalText label;
        private RectangleF preview;
        private RectangleF amplitudeLabel, periodLabel;
        public WaveEditor(Parameter<WaveSettings> wave,AnsiSkiaRenderer renderer)
            : this(wave,renderer,[]) { }
        private WaveEditor(Parameter<WaveSettings> wave,AnsiSkiaRenderer renderer,List<ILayoutParticipant> parts)
            : base(wave,new CrystalLayoutHost(new LayoutParticipant((o,s,orientation) =>
            {
                var slots = new List<LayoutSlot>(); float y = 0;
                for(int i=0;i<parts.Count;i++)
                {
                    float h = i==3 ? Math.Max(0,s.Height-y) : Math.Min(35,s.Height/4);
                    float labelWidth = Math.Min(135,s.Width*.45f);
                    float offset = i < 2 ? labelWidth : 0;
                    if (i < 2 && h>0 && parts[i+4].Suggest((labelWidth,h)).FirstOrDefault() is {} labelPlan)
                        slots.Add(new(labelPlan,(0,y)));
                    if(h>0 && parts[i].Suggest((s.Width-offset,h)).FirstOrDefault() is {} p) slots.Add(new(p,(offset,y)));
                    if (i==3) break;
                    y+=h;
                }
                return [new(o,s,"Wave settings",orientation,slots)];
            },Arrange)))
        {
            this.wave=wave;
            amplitude=new(()=>wave.Value.Amplitude,v=>TryCommit(wave.Value with {Amplitude=v}),-1,1);
            period=new(()=>wave.Value.Period,v=>TryCommit(wave.Value with {Period=v}),.1f,3);
            label=new("",renderer); symmetry=new(label);
            symmetry.Activated+=_=>TryCommit(wave.Value with {Symmetric=!wave.Value.Symmetric});
            var plot=new LayoutParticipant((o,s,_)=>[new(o,s,"Wave preview")],
                (p,at)=>preview=new(at.X,at.Y,p.Size.Width,p.Size.Height));
            var ampLabel = new LayoutParticipant((o,s,_)=>[new(o,s,"Amplitude")],
                (p,at)=>amplitudeLabel=new(at.X,at.Y,p.Size.Width,p.Size.Height));
            var perLabel = new LayoutParticipant((o,s,_)=>[new(o,s,"Period")],
                (p,at)=>periodLabel=new(at.X,at.Y,p.Size.Width,p.Size.Height));
            parts.AddRange([amplitude.Layout,period.Layout,symmetry.Layout,plot,ampLabel,perLabel]);
            Host.Bind(ampLabel,c=>DrawLabel(c,renderer,amplitudeLabel,$"Amplitude {wave.Value.Amplitude:G3}"));
            Host.Bind(perLabel,c=>DrawLabel(c,renderer,periodLabel,$"Period {wave.Value.Period:G3}"));
            Host.Bind(amplitude.Layout,amplitude.OnDraw,amplitude,amplitude);
            Host.Bind(period.Layout,period.OnDraw,period,period);
            Host.Bind(symmetry); Host.Bind(plot,Draw);
            Initialize();
        }
        private static void DrawLabel(SKCanvas canvas,AnsiSkiaRenderer renderer,RectangleF r,string text)
        {
            using var font=new SKFont(renderer.GetTypeface(renderer.FontFamily),13);
            using var paint=new SKPaint{Color=SKColors.White,IsAntialias=true};
            canvas.DrawText(text,r.X+3,r.Y+r.Height*.65f,font,paint);
        }
        private void Draw(SKCanvas canvas)
        {
            var r=preview;
            if(r.Width<=0||r.Height<=0)return;
            using var paint=new SKPaint{Color=new SKColor(88,246,221),IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=2};
            using var path=new SKPath();
            for(int i=0;i<=160;i++)
            {
                float t=i/160f, v=wave.Value.Amplitude*MathF.Sin(MathF.Tau*t/wave.Value.Period);
                if(wave.Value.Symmetric)v=MathF.Abs(v);
                float x=r.X+t*r.Width,y=r.Y+r.Height*(.5f-.4f*v);
                if(i==0)path.MoveTo(x,y);else path.LineTo(x,y);
            }
            canvas.DrawPath(path,paint);
        }
        protected override void Present(object? actual,bool preserveDraft)
        {
            amplitude.Refresh(); period.Refresh();
            label.Text=$"Symmetric: {wave.Value.Symmetric}";
        }
        protected override void DisposePresentation()
        { amplitude.Dispose();period.Dispose();symmetry.Dispose();label.Dispose(); }
    }
}
