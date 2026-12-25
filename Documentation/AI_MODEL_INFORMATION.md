# AI Model Information & Commercial Licensing — Background Eraser Pro

Background Eraser Pro uses **Microsoft.ML.OnnxRuntime (MIT License)** for 100% local, offline inference on the user's computer. **No models are silently downloaded**, and **no images are ever uploaded to any cloud API**.

## Supported Commercially Permissive Model Profiles

| Model ID | Filename | License | Upstream Repo | Input Size | Typical Size | Notes |
|---|---|---|---|---|---|---|
| `u2netp` | `u2netp.onnx` | Apache-2.0 | https://github.com/xuebinqin/U-2-Net | 320×320 | ~4.4 MB | **Recommended default** for 4–8 GB RAM / older Core i5 CPUs. Verified in tests (`SHA-256: 309c8469258dda742793dce0ebea8e6dd393174f89934733ecc8b14c76f4ddd8`). |
| `u2net` | `u2net.onnx` | Apache-2.0 | https://github.com/xuebinqin/U-2-Net | 320×320 | ~176 MB | Higher general foreground quality than U-2-NetP. |
| `isnet-general` | `isnet-general-use.onnx` | Apache-2.0 | https://github.com/xuebinqin/DIS | 1024×1024 | ~178 MB | Crisp silhouettes & intricate objects; 16 GB RAM recommended. |
| `modnet` | `modnet.onnx` | Apache-2.0 | https://github.com/ZHKKKe/MODNet | 512×512 | ~25.9 MB | Fast trimap-free portrait matting (repo GIF files excluded). |
| `birefnet-general` | `birefnet-general.onnx` | MIT | https://github.com/ZhengPeng7/BiRefNet | 1024×1024 | ~220 MB | State-of-the-art hair/fur/fine-detail segmentation (`ApplySigmoid = true`). |

## Explicitly Excluded Non-Commercial Models

- **BRIA RMBG-1.4 / RMBG-2.0 / RMBG-3.0**: Released under non-commercial terms (`CC BY-NC 4.0` or separate commercial license required from Bria AI). Intentionally excluded from `ModelCatalog`.

## Important Legal Due Diligence Note (Training Datasets)

While the model code and released weights above carry **MIT** or **Apache-2.0** licenses, several academic saliency/segmentation datasets used to train public research checkpoints (e.g., DUTS-TR, DIS5K) carry research-only dataset terms. Authors such as BiRefNet explicitly state their assessment that the MIT license applies to released weights, whereas commercial publishers should consult legal counsel before **bundling** third-party weights directly inside a paid Store installer.

For maximum legal safety, Background Eraser Pro ships **without bundled third-party weights** and lets users explicitly import verified `.onnx` files into `%LOCALAPPDATA%\NitaiStudio\BackgroundEraserPro\Models\`.

## Real Inference Verification Status

- Tested on Linux x64 with **.NET 10.0.115**, **Microsoft.ML.OnnxRuntime 1.32.0**, and **U-2-NetP (`u2netp.onnx`, 4,574,861 bytes, Apache-2.0)** against the attached showcase artwork (`Background_Eraser_Pro_Showcase-umqw59.jpg`).
- Preprocessing (`NCHW` & `NHWC`), forward inference, CPU fallback reporting (`DirectMlAutoFallback` → `CPU (Fallback)`), bilinear upscale, edge refinement, foreground mask coverage assertion, and cancellation token handling all passed.
