using BackgroundEraserPro.Core.ImageProcessing;
using BackgroundEraserPro.Core.MaskProcessing;
using BackgroundEraserPro.Core.Models;
using SkiaSharp;

namespace BackgroundEraserPro.Core.EdgeRefinement;

public interface IEdgeRefinementService
{
    AlphaMask ComputeRefinedMask(SKBitmap sourceRgb, AlphaMask baseMask, ProjectEdgeState options);
    SKBitmap RenderRefinedForeground(ImageDocument doc, ProjectEdgeState options);
    void ApplyRefinementToDocument(ImageDocument doc, ProjectEdgeState options);
}

public sealed class EdgeRefinementService : IEdgeRefinementService
{
    public AlphaMask ComputeRefinedMask(SKBitmap sourceRgb, AlphaMask baseMask, ProjectEdgeState options)
    {
        var mask = baseMask.Clone();

        // 1. Expand or contract mask boundary
        if (options.ExpandContractPixels != 0)
            mask = MaskOperations.ExpandOrContract(mask, options.ExpandContractPixels);

        // 2. Smooth jagged pixel edges
        if (options.SmoothRadius > 0.1f)
            mask = MaskOperations.GaussianBlur(mask, options.SmoothRadius);

        // 3. Hair & fine-detail luminance-guided transition refinement
        if (options.HairRefinementEnabled)
            mask = MaskOperations.RefineFineDetails(sourceRgb, mask);

        // 4. Mask blur (global softness)
        if (options.MaskBlurRadius > 0.1f)
            mask = MaskOperations.GaussianBlur(mask, options.MaskBlurRadius);

        // 5. Contrast and binary threshold
        if (Math.Abs(options.MaskContrast) > 0.001f || options.MaskThreshold > 0.001f)
            mask = MaskOperations.ApplyContrastAndThreshold(mask, options.MaskContrast, options.MaskThreshold);

        // 6. Final feathering
        if (options.FeatherRadius > 0.1f)
            mask = MaskOperations.GaussianBlur(mask, options.FeatherRadius);

        return mask;
    }

    public SKBitmap RenderRefinedForeground(ImageDocument doc, ProjectEdgeState options)
    {
        using var baseFg = doc.RenderForegroundBitmap(overrideMask: null, applyAdjustments: true);
        var refinedMask = ComputeRefinedMask(doc.SourceBitmap, doc.Mask, options);

        // Apply refined alpha
        var dst = baseFg.GetPixelSpan();
        int total = doc.Width * doc.Height;
        for (int i = 0; i < total; i++)
            dst[i * 4 + 3] = refinedMask.Data[i];

        if (options.DecontaminateStrength > 0.01f || options.FringeRemovalStrength > 0.01f)
        {
            var decontaminated = MaskOperations.DecontaminateEdges(
                baseFg, refinedMask, options.DecontaminateStrength, options.FringeRemovalStrength);
            return decontaminated;
        }

        return baseFg.Copy();
    }

    public void ApplyRefinementToDocument(ImageDocument doc, ProjectEdgeState options)
    {
        var before = doc.Mask.Clone();
        var refined = ComputeRefinedMask(doc.SourceBitmap, doc.Mask, options);
        doc.Mask.CopyFrom(refined);
        doc.EdgeRefinement = new ProjectEdgeState
        {
            SmoothRadius = options.SmoothRadius,
            FeatherRadius = options.FeatherRadius,
            ExpandContractPixels = options.ExpandContractPixels,
            DecontaminateStrength = options.DecontaminateStrength,
            FringeRemovalStrength = options.FringeRemovalStrength,
            MaskBlurRadius = options.MaskBlurRadius,
            MaskContrast = options.MaskContrast,
            MaskThreshold = options.MaskThreshold,
            HairRefinementEnabled = options.HairRefinementEnabled
        };

        var delta = AlphaMask.CreateDelta(before, doc.Mask, "Edge Refinement");
        if (delta is not null)
        {
            doc.History.Record(new MaskDeltaHistoryEntry(doc.Mask, delta));
            doc.IsDirty = true;
        }
    }
}
