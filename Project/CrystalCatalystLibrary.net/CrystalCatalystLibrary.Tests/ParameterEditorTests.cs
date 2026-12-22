using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using CrystalUIShowcase;
using JWCEssentials.net.Binding;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class ParameterEditorTests
{
    private static CrystalParameterEditorOptions Options(AnsiSkiaRenderer renderer) =>
        new(() => new CrystalTextEditor(RectangleF.Empty, renderer), renderer);

    [Fact]
    public void DraftsDoNotWriteAndExternalChangesReplaceThem()
    {
        var renderer = new AnsiSkiaRenderer();
        var p = new Parameter<float>("scalar", new("Scalar", "", 1.5f, validate: f => float.IsFinite(f) ? null : "Finite only"));
        using var a = new CrystalTextParameterEditor(p, Options(renderer));
        using var b = new CrystalTextParameterEditor(p, Options(renderer), step: .5);
        using var c = new CrystalSliderParameterEditor(p, 0, 1);
        int changes = 0, validation = 0;
        p.ValueChanged += _ => changes++;
        a.ValidationChanged += () => validation++;
        a.Field.Text = "-";
        Assert.NotNull(a.ValidationError);
        Assert.Equal(1.5f, p.Value);
        Assert.True(c.Slider!.Extended);
        Assert.Equal(0, changes);
        b.Step(1);
        Assert.Equal(2f, p.Value);
        Assert.Equal("2", a.Field.Text);
        Assert.Null(a.ValidationError);
        Assert.Equal(2, validation);
        Assert.Equal(1, changes);
        a.Field.Text = "3.00";
        Assert.Equal(3f,p.Value);
        Assert.Equal("3.00",a.Field.Text);
        Assert.Equal("3",b.Field.Text);
        a.Field.Text = "NaN";
        a.RevertDraft();
        Assert.Equal("3",a.Field.Text);
        Assert.Equal(2,changes);
        c.Synchronize();
        Assert.Equal(2,changes);
    }

    [Fact]
    public void NormalizationCoordinatedWritesAndReadOnlyAreHonored()
    {
        var renderer = new AnsiSkiaRenderer();
        int storage = 4, writes = 0;
        var p = new Parameter<int>("n",new("N","",4),()=>storage,v=> { writes++;storage=v/2*2; });
        using var e = new CrystalTextParameterEditor(p, Options(renderer),new(v => (int)v! > 10 ? "Too big" : null,
            v => p.Value=(int)v!),step:1);
        e.Field.Text="7";
        Assert.Equal(6,storage);
        Assert.Equal("6",e.Field.Text);
        e.Field.Text="11";
        Assert.Equal("Too big",e.ValidationError);
        Assert.Equal(1,writes);
        e.Enabled=false;
        e.Step(1);
        Assert.Equal(1,writes);
        storage=8;
        e.Synchronize();
        Assert.Equal("8",e.Field.Text);
        Assert.Equal(1,writes);
        var ro = new Parameter<int>("ro",new("Read-only","",0),()=>storage);
        using var r = new CrystalTextParameterEditor(ro,Options(renderer),step:1);
        Assert.True(r.Field.IsReadOnly);
        Assert.False(r.TryCommit(9));
        Assert.Equal(8,storage);
    }

    [Fact]
    public void CatalogNamesOverridesAndIndependentScopes()
    {
        var renderer = new AnsiSkiaRenderer();
        var o=Options(renderer);
        var catalog=new CrystalParameterEditors(o);
        var p=new Parameter<int>("p",new("P","",1));
        var q=new Parameter<int>("q",new("Q","",2));
        catalog.Register<int>(v=>new CrystalTextParameterEditor(v,o,step:1),"step");
        catalog.Register(p,v=>new CrystalTextParameterEditor(v,o,step:2),"step");
        ICrystalParameterEditorSource source=catalog;
        using var a=source.Create(p,"step");
        using var b=source.Create(q,"step");
        Assert.IsType<CrystalTextParameterEditor>(a).Step(1);
        Assert.IsType<CrystalTextParameterEditor>(b).Step(1);
        Assert.Equal(3,p.Value);
        Assert.Equal(3,q.Value);
        Assert.Throws<NotSupportedException>(()=>source.Create(p,"missing"));
        Assert.Throws<NotSupportedException>(()=>new CrystalParameterEditors(o).Create(p,"step"));
        Assert.Throws<ArgumentException>(()=>catalog.Register<int>(v=>new CrystalTextParameterEditor(v,o),"step"));
        using var defaultEditor=source.Create(p);
        Assert.Same(p,defaultEditor.Parameter);
        var flag=new Parameter<bool>("bool",new("Bool","",false));
        using var choice=source.Create(flag);
        Assert.IsType<CrystalChoiceParameterEditor>(choice).ChooseNext();
        Assert.True(flag.Value);
        var custom=new Parameter<Specimen>("custom",new("Custom","",new(0,false),validate: v=>v.X>=0?null:"Negative X"));
        Assert.Throws<NotSupportedException>(()=>source.Create(custom));
        catalog.Register<Specimen>(v=>new SpecimenEditor(v));
        using var compound=source.Create(custom);
        int notifications=0;custom.ValueChanged+=_=>notifications++;
        Assert.True(((SpecimenEditor)compound).TryCommit(custom.Value with { X=2, Flag=true }));
        Assert.Equal(1,notifications);
        Assert.Equal(new Specimen(2,true),custom.Value);
        Assert.False(((SpecimenEditor)compound).TryCommit(new Specimen(-1,false)));
        Assert.Equal(1,notifications);
        Assert.Equal(new Specimen(2,true),custom.Value);

        catalog.Register(v=>ReferenceEquals(v,custom),v=>new IndependentEditor(v),"independent");
        using var independent=source.Create(custom,"independent");
        Assert.IsType<IndependentEditor>(independent);
        Assert.Same(custom,independent.Parameter);
        Assert.Throws<NotSupportedException>(()=>source.Create(q,"independent"));
    }

    [Fact]
    public void EditorWithdrawsCaptureAndDoesNotObserveAfterDisposal()
    {
        var renderer=new AnsiSkiaRenderer();
        var p=new Parameter<float>("v",new("V","",.25f));
        var editor=new CrystalTextParameterEditor(p,Options(renderer),sliderRange:(0,1));
        var root=new CrystalLayoutHost(editor.Host.Layout);
        root.Bind(editor.Host);
        var plan=root.Layout.Suggest((300,40)).Single();
        root.Layout.Arrange(plan,(0,0));
        root.SetFocus(true);
        root.PointerDown(new PointF(230,20),CrystalMouseButton.Left);
        editor.Enabled=false;
        float before=p.Value;
        root.PointerMove(new PointF(299,20));
        Assert.Equal(before,p.Value);
        root.Unbind(editor.Host.Layout);
        editor.Dispose();
        p.Value=.75f;
        root.Dispose();
    }

    [Fact]
    public void ShowcaseParameterPageNegotiatesAndDraws()
    {
        using var panel=new ShowcasePanel(new CrystalPanelServices());
        using var session=new CrystalPanelSession(panel,false,new CrystalPanelWindowOptions {HandleCommand=panel.Handle},()=>{},_=>{});
        session.Resize(1120,760);
        session.FocusRoot();
        session.PointerDown(1000,20,CrystalMouseButton.Left);
        session.PointerUp(1000,20,CrystalMouseButton.Left);
        foreach(var (w,h) in new[]{(1120,760),(650,700),(320,250),(1120,760)})
        {
            session.Resize(w,h);
            using var bmp=new SKBitmap(w,h);
            using var canvas=new SKCanvas(bmp);
            panel.Host.OnDraw(canvas);
        }
        session.PointerDown(40,105,CrystalMouseButton.Left);
        session.PointerUp(40,105,CrystalMouseButton.Left);
        Assert.IsType<CrystalTextEditor>(panel.Host.FocusedLeaf);
    }

    private sealed record Specimen(int X,bool Flag);
    private sealed class SpecimenEditor : CrystalParameterEditor
    {
        internal SpecimenEditor(Parameter<Specimen> p) : base(p, new CrystalLayoutHost(
            new LayoutParticipant((o,s,_)=>[new(o,s,"Custom")],(_,_)=>{}))) { Initialize(); }
        protected override void Present(object? actual,bool preserveDraft) {}
        protected override void DisposePresentation() {}
    }

    private sealed class IndependentEditor(IParameter parameter) : ICrystalParameterEditor
    {
        public IParameter Parameter => parameter;
        public CrystalLayoutHost Host { get; } = new(new LayoutParticipant((o,s,_)=>[new(o,s,"Independent")],(_,_)=>{}));
        public bool Enabled { get=>Host.Enabled; set=>Host.Enabled=value; }
        public string? ValidationError => null;
        public event Action? ValidationChanged { add {} remove {} }
        public void Synchronize() {}
        public void RevertDraft() {}
        public void Dispose()=>Host.Dispose();
    }
}
