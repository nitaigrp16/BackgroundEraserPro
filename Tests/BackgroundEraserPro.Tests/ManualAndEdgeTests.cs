using BackgroundEraserPro.Core.BackgroundRemoval;
using BackgroundEraserPro.Core.EdgeRefinement;
using BackgroundEraserPro.Core.MaskProcessing;
using BackgroundEraserPro.Core.Models;

namespace BackgroundEraserPro.Tests;

public sealed class ManualAndEdgeTests
{
    private readonly ManualRemovalService _manual = new();
    private readonly EdgeRefinementService _edge = new();

    [Fact]
    public void EraserBrush_And_RestoreBrush_UpdateAlphaAndSupportUndoRedo()
    {
        using var doc = TestHelpers.CreateTestDocument(120, 120);
        Assert.Equal(255, doc.Mask[60, 60]);

        _manual.ApplyBrushStroke(doc, [(60f, 60f), (70f, 60f)], new BrushSettings(Size: 24, Hardness: 1f, Opacity: 1f, Feather: 0f), restore: false);
        Assert.Equal(0, doc.Mask[60, 60]);
        Assert.Equal(0, doc.Mask[70, 60]);
        Assert.Equal(255, doc.Mask[10, 10]); // untouched

        // Restore brush (size 16 => radius 8) brings (60,60) back while leaving (70,60) erased
        _manual.ApplyBrushStroke(doc, [(60f, 60f)], new BrushSettings(Size: 16, Hardness: 1f, Opacity: 1f, Feather: 0f), restore: true);
        Assert.Equal(255, doc.Mask[60, 60]);
        Assert.Equal(0, doc.Mask[70, 60]);

        // Undo restore -> erased again
        Assert.True(doc.History.Undo());
        Assert.Equal(0, doc.Mask[60, 60]);

        // Undo erase -> fully opaque again
        Assert.True(doc.History.Undo());
        Assert.Equal(255, doc.Mask[60, 60]);

        // Redo erase -> erased again
        Assert.True(doc.History.Redo());
        Assert.Equal(0, doc.Mask[60, 60]);
    }

    [Fact]
    public void MagicEraser_Contiguous_LeavesEnclosedIsland_NonContiguous_RemovesBoth()
    {
        using var docContig = TestHelpers.CreateTestDocument(160, 160);
        _manual.ApplyMagicEraser(docContig, 5, 5, new MagicEraserOptions(Tolerance: 15, Contiguous: true, FeatherRadius: 0, SmoothEdges: false));
        Assert.Equal(0, docContig.Mask[5, 5]);      // outer bg erased
        Assert.Equal(255, docContig.Mask[60, 50]);  // red subject preserved
        Assert.Equal(255, docContig.Mask[80, 80]);  // enclosed blue island preserved!

        using var docGlobal = TestHelpers.CreateTestDocument(160, 160);
        _manual.ApplyMagicEraser(docGlobal, 5, 5, new MagicEraserOptions(Tolerance: 15, Contiguous: false, FeatherRadius: 0, SmoothEdges: false));
        Assert.Equal(0, docGlobal.Mask[5, 5]);      // outer bg erased
        Assert.Equal(255, docGlobal.Mask[60, 50]);  // red subject preserved
        Assert.Equal(0, docGlobal.Mask[80, 80]);    // enclosed blue island ALSO erased!
    }

    [Fact]
    public void ColorSelection_Eyedropper_Invert_And_RemoveSelectedBackground()
    {
        using var doc = TestHelpers.CreateTestDocument(160, 160);
        var sampled = _manual.SampleColor(doc, 5, 5);
        Assert.Equal(20, sampled.R);
        Assert.Equal(110, sampled.G);
        Assert.Equal(220, sampled.B);

        _manual.SelectColorRange(doc, new ColorSelectionOptions(sampled, Tolerance: 15, FeatherRadius: 0));
        Assert.NotNull(doc.SelectionMask);
        Assert.Equal(255, doc.SelectionMask![5, 5]);
        Assert.Equal(0, doc.SelectionMask[55, 50]);

        _manual.InvertSelection(doc);
        Assert.Equal(0, doc.SelectionMask[5, 5]);
        Assert.Equal(255, doc.SelectionMask[55, 50]);

        _manual.InvertSelection(doc);
        _manual.RemoveSelectedBackground(doc);
        Assert.Equal(0, doc.Mask[5, 5]);
        Assert.Equal(255, doc.Mask[55, 50]);
    }

    [Fact]
    public void MaskInvert_And_ResetMask_WorkCorrectly()
    {
        using var doc = TestHelpers.CreateTestDocument(80, 80);
        _manual.ApplyBrushStroke(doc, [(10, 10)], new BrushSettings(Size: 12, Hardness: 1f, Opacity: 1f, Feather: 0f), restore: false);
        Assert.Equal(0, doc.Mask[10, 10]);

        _manual.InvertMask(doc);
        Assert.Equal(255, doc.Mask[10, 10]);
        Assert.Equal(0, doc.Mask[70, 70]);

        _manual.ResetMask(doc);
        Assert.Equal(255, doc.Mask[70, 70]);
    }

    [Fact]
    public void UndoRedoHistory_EnforcesStepAndByteBudgets()
    {
        var history = new UndoRedoHistory(maxSteps: 3, maxBytes: 500);
        int val = 0;
        for (int i = 1; i <= 5; i++)
        {
            int prev = val;
            val = i;
            int next = val;
            history.Record(new DelegateHistoryEntry($"Step {i}", 150, () => val = prev, () => val = next));
        }
        Assert.True(history.UndoCount <= 3);
        Assert.True(history.TotalEstimatedBytes <= 500);
    }

    [Fact]
    public void EdgeRefinement_ExpandContract_Feather_Threshold_And_Decontaminate()
    {
        using var doc = TestHelpers.CreateTestDocument(100, 100);
        _manual.ApplyMagicEraser(doc, 0, 0, new MagicEraserOptions(15, true, 0, false));

        var expanded = _edge.ComputeRefinedMask(doc.SourceBitmap, doc.Mask, new ProjectEdgeState { ExpandContractPixels = 3 });
        var contracted = _edge.ComputeRefinedMask(doc.SourceBitmap, doc.Mask, new ProjectEdgeState { ExpandContractPixels = -3 });
        Assert.True(expanded.ComputeForegroundRatio() > doc.Mask.ComputeForegroundRatio());
        Assert.True(contracted.ComputeForegroundRatio() < doc.Mask.ComputeForegroundRatio());

        var feathered = _edge.ComputeRefinedMask(doc.SourceBitmap, doc.Mask, new ProjectEdgeState { FeatherRadius = 3f, HairRefinementEnabled = true });
        Assert.Contains(feathered.Data, a => a > 0 && a < 255); // smooth alpha gradient present

        using var decontam = _edge.RenderRefinedForeground(doc, new ProjectEdgeState
        {
            FeatherRadius = 2f,
            DecontaminateStrength = 0.7f,
            FringeRemovalStrength = 0.6f
        });
        Assert.Equal(100, decontam.Width);
        Assert.Equal(100, decontam.Height);
    }
}
