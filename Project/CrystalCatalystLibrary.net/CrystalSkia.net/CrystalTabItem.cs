using CrystalLayout;

namespace CrystalSkia.net;

/// <summary>Stable tab identity; the logical header layout is available even when no presentation is acquired.</summary>
public interface ICrystalTabItem
{
    ILayoutParticipant HeaderLayout { get; }
    event Action? HeaderLayoutChanged;
    CrystalPresentation AcquireHeader();
    void ReleaseHeader(CrystalPresentation presentation);
    CrystalPresentation AcquireContent();
    void ReleaseContent(CrystalPresentation presentation);
}

/// <summary>Delegate-backed logical tab. Presentation ownership belongs to the supplying callbacks.</summary>
public sealed class CrystalTabItem(
    ILayoutParticipant headerLayout,
    Func<CrystalPresentation> acquireHeader, Action<CrystalPresentation> releaseHeader,
    Func<CrystalPresentation> acquireContent, Action<CrystalPresentation> releaseContent) : ICrystalTabItem
{
    public ILayoutParticipant HeaderLayout { get; } = headerLayout ?? throw new ArgumentNullException(nameof(headerLayout));
    public event Action? HeaderLayoutChanged;
    public CrystalPresentation AcquireHeader() => acquireHeader();
    public void ReleaseHeader(CrystalPresentation presentation) => releaseHeader(presentation);
    public CrystalPresentation AcquireContent() => acquireContent();
    public void ReleaseContent(CrystalPresentation presentation) => releaseContent(presentation);

    public void InvalidateHeader()
    {
        if (HeaderLayout is LayoutOfferParticipant offer) offer.Invalidate();
        else if (HeaderLayout is LayoutParticipant bounded) bounded.Invalidate();
        HeaderLayoutChanged?.Invoke();
    }

    public static CrystalTabItem Borrow(ILayoutParticipant layout, CrystalPresentation header, CrystalPresentation content) =>
        new(layout, () => header, _ => { }, () => content, _ => { });

    public static CrystalTabItem Borrow(ILayoutParticipant layout, CrystalLayoutHost header, CrystalLayoutHost content) =>
        Borrow(layout, new CrystalPresentation(header.Layout, header.OnDraw, header, header),
            new CrystalPresentation(content.Layout, content.OnDraw, content, content));
}
