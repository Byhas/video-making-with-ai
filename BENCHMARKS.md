# Local verification and model benchmarks

## Laptop

| Component | Observed |
|---|---|
| Windows 11 | Build 26120, x64 |
| CPU | Intel Core i7-11800H, 16 logical processors |
| RAM | 15.71 GiB visible, 5.25 GiB available at inspection |
| GPU | NVIDIA GeForce RTX 3060 Laptop GPU, 6,144 MiB VRAM |
| Storage | 79.75 GiB free before downloads |
| Driver | NVIDIA 516.59, CUDA driver API 11.7 |
| Toolkit | CUDA 12.1 installed |

A CUDA kernel compiled and executed through the driver API and returned 42. The installed CUDA 12.1 toolkit and 516.59 driver fall outside NVIDIA's listed Windows compatibility floor for CUDA 12.x. The tested generative still-image pipeline and neural post-processing use Vulkan. No driver update or firmware changes were performed. [NVIDIA CUDA compatibility](https://docs.nvidia.com/cuda/archive/12.8.0/cuda-toolkit-release-notes/index.html)

## Measured Stable Diffusion 1.5 runs

The same prompt, seed and 12 steps were used in each run, with the preset adding its style instructions. The checkpoint was 1,566,768,416 bytes. The model generated a 640×384 still, then the app produced a 15-second 852×480, 24 FPS MP4 using a camera push-in. Timings include launch, inference, and rendering. RAM and VRAM are sampled totals for the machine. The energy estimate uses sampled GPU board power. Laptop power at the wall and CPU temperature were unavailable.

| Preset | End-to-end | Peak sampled GPU | Peak sampled VRAM | Peak sampled RAM | Estimated GPU energy |
|---|---:|---:|---:|---:|---:|
| Cinematic landscape | 12.22 s | 60 °C | 2,344 MiB | 10.59 GiB | 0.000217 kWh |
| Anime palette | 11.42 s | 63 °C | 2,344 MiB | 10.14 GiB | 0.000208 kWh |
| 3D cartoon palette | 11.62 s | 65 °C | 2,347 MiB | 10.50 GiB | 0.000215 kWh |

Each run sampled 100% GPU utilization at least once. The comparison image contains the 3D cartoon, anime, and cinematic outputs from top to bottom. All three kept the boat and water. The lighthouse and intended style detail were weak or missing. A single still per style is insufficient to score character consistency. The small timing difference reflects individual runs of one model. It does not establish a model ranking. [Model and license](https://huggingface.co/second-state/stable-diffusion-v1-5-GGUF)

## Measured Wan VACE 1.3B runs

The test reused the same subject prompt, style directions, seed, and final export settings as the Stable Diffusion benchmark. Wan used 16 denoising steps and generated 33 native 320×192 frames at 12 FPS. The 15-second assembled previews slow the 2.75-second native source and hold the final frame. The 1.63 GB Q5_K_M transformer, 3.66 GB Q4_K_M text encoder, and 0.25 GB VAE total 5.54 GB. The tested profile ran the encoder on the CPU and the diffusion network and VAE on the NVIDIA GPU.

| Preset | End-to-end | Peak sampled GPU | Peak sampled VRAM | Peak sampled RAM | Estimated GPU energy |
|---|---:|---:|---:|---:|---:|
| Cinematic landscape | 156.33 s | 78 °C | 3,290 MiB | 12.34 GiB | 0.003040 kWh |
| Anime palette | 161.55 s | 79 °C | 3,395 MiB | 12.54 GiB | 0.003019 kWh |
| 3D cartoon palette | 159.47 s | 80 °C | 3,312 MiB | 12.30 GiB | 0.003047 kWh |

All three runs reached 100% sampled GPU utilization. Wan produced a recognizable lighthouse and more distinct style changes. The boat was mostly absent or hard to identify. Native motion was visible but subtle, and the low native resolution softened details. The benchmark did not use a recurring character, so identity preservation remains unscored. [Quantized model and license](https://huggingface.co/moonbox-dev/Wan2.1-VACE-1.3B-GGUF) · [VAE and text encoder](https://huggingface.co/off-grid-ai/Video-Companions-GGUF)

Stable Diffusion used the least memory and finished fastest for still-based scenes. Wan delivered the strongest lighthouse and style adherence on this prompt and generated motion directly. The hybrid workflow is the practical default for this laptop. Use stills for coverage and reserve Wan for shots where motion matters.

## Sample and enhancement checks

- The still-animation assembly of **The Last Beacon** took 110.13 seconds. It reused the first validated scene image and generated the other five during that run. It peaked at 65 °C, 2,346 MiB of sampled GPU memory, and 10.61 GiB of sampled system RAM. The estimated GPU-only energy was 0.001613 kWh.
- The delivered hybrid assembly reused the five retained Stable Diffusion stills and generated a reference-conditioned motion shot with Wan. It took 207.12 seconds, including 169.33 seconds for that scene. Peak samples were 76 °C, 3,299 MiB VRAM, and 12.49 GiB system RAM. Estimated GPU-only energy was 0.003617 kWh. The native motion file contained 33 frames at 320×192 and 12 FPS. It was retimed and interpolated into a five-second shot.
- FFprobe decoded 1,440 frames at 1920×1080 and 24 FPS. The MP4 lasted 60.000 seconds and contained one AAC narration and music mix plus selectable English, Arabic, and German subtitle tracks. The clip passed FFmpeg's full decode. Sample peak audio was −2.9 dBFS.
- RIFE v4.6 generated a 640×360 intermediate frame in 2.70 seconds including Windows process startup. A second test through the GUI combined RIFE and Real-ESRGAN with a still and imported video, and exported 360 frames in a 15-second 270×480 portrait MP4. [RIFE](https://github.com/nihui/rife-ncnn-vulkan) · [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN)
- The verification script generated Arabic and German dubs with an imported background track, checked the expected streams, and confirmed that both cached visual assets retained their original modification time. The repeat render reused both completed scene checkpoints.
- Qwen and Argos drafted projects in English, German, and Arabic. Argos produced separate Arabic and German subtitle strings from the English draft. The German output stayed close to the test line. The Arabic test had minor issues with gender and name rendering, so a manual language review remains important.
- The export stress checks decoded all 900 frames of a 15-second 3840×2160, 60 FPS export and all 43,200 frames of a 30-minute 852×480, 24 FPS export. Both used procedural shots. The completed files were 9.53 MB and 54.72 MB, and rendering took 10.69 seconds and 54.05 seconds respectively.

## Video model screening

These are upstream specifications and implementation choices. Published runtime figures do not substitute for local measurements.

| Candidate | Published profile | Laptop assessment |
|---|---|---|
| Wan 2.1 T2V 1.3B | Upstream reference setup lists 8.19 GB VRAM | Above physical VRAM with the reference setup. A smaller quantized related VACE 1.3B build is the experimental path. |
| Wan 2.2 TI2V 5B | Upstream reference command lists at least 24 GB VRAM for 720p | The reference setup exceeds available VRAM. |
| Wan 2.1 14B | Larger 14B variants for text or image generation | Deferred given the laptop's VRAM and RAM. A 14B Q4_K_M transformer alone is listed at 9.73 GB, before companions and working memory. |
| LTX-Video 2B distilled | Listed 0.9.8 checkpoint is 6.34 GB before the text encoder | Deferred pending a lower-memory model assembly and license review. |
| CogVideoX 2B | Diffusers documents sequential offload below 4 GB VRAM | Candidate for a later benchmark with a compatible runtime. Upstream describes a substantial speed trade-off. |
| Stable Video Diffusion XT | Image-to-video model trained for 25 frames at 1024×576 | Deferred. Commercial use is subject to Stability AI's model terms. |

[Wan 2.1](https://github.com/Wan-Video/Wan2.1) · [Wan 2.2](https://github.com/Wan-Video/Wan2.2) · [Wan 14B GGUF](https://huggingface.co/city96/Wan2.1-T2V-14B-gguf) · [LTX model files](https://huggingface.co/Lightricks/LTX-Video/tree/main) · [CogVideoX](https://huggingface.co/docs/diffusers/main/en/api/pipelines/cogvideox) · [Stable Video Diffusion XT](https://huggingface.co/stabilityai/stable-video-diffusion-img2vid-xt)
