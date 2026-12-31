using CrystalCatalystLibrary.net;

namespace CrystalSkia.net;

// A collection can forward traversal to its realized children without requiring a
// particular list implementation or exposing its internal interaction router.
internal interface ICrystalCollectionFocusScope
{
    ICrystal? FocusedLeaf { get; }
    bool MoveFocus(bool backwards);
    void FocusEdge(bool backwards);
}
