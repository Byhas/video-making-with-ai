# AI Film & YouTube Studio

Open **dist/AI Film Studio.exe** or use **AI Film Studio** in the Windows Start Menu or on the Desktop. The workspace holds the app, model files, footage, and projects. **dist/Film Studio Setup.exe** repairs or removes the shortcuts for the current Windows user. Keep the two executables in the `dist` folder next to the workspace's `dependencies` and `projects` folders. [Watch the Full HD sample](<projects/The Last Beacon AI/export.mp4>) · [Measured tests](BENCHMARKS.md)

## Make a film

1. Select **Quick film** to draft and render from a topic using the dashboard settings. For storyboard review before rendering, select **Load sample**, **Paste script**, or **Draft from idea**. A blank line in a pasted script starts a new scene. Fill in **Scene sec.** to set a specific scene length. The remaining time is shared by the scenes with blank lengths.
2. Edit the storyboard. Attach an image or clip in any row. Enable **Stable Diffusion artwork** to create stills for rows without media. Use **Visual prompt** to describe the content and framing of the shot. Use **Wan motion** on a row to request a short video from its visual prompt, optionally conditioned on its attached still.
3. Use **Translate subtitles** to fill missing translations and review the result. Select a different narration language to dub from that language's subtitle text. Set the original narration language before first saving a new script. Add character notes, reference images, and voice preferences in **Characters**, then enter saved names in the storyboard. The first assigned image can condition a Wan scene when no image is attached directly.
4. Choose export height, aspect ratio, frame rate, and duration. **RIFE motion interpolation** affects all scenes and supports scenes up to 30 seconds. **Real-ESRGAN stills** applies only to still images.
5. Select **Generate MP4**. Use **Preview MP4** to open the result in your default Windows player. Use **Open exports** for the editable project, MP4, thumbnail, SRT files, quality report, and title/description.

The app renders locally without sign-in or cloud services. Cancelled or interrupted jobs can reuse completed scenes when you select **Generate MP4** again. Editing subtitle text alone can reuse scene assets. A language change creates new speech and reuses the saved visual assets. GPU telemetry is sampled during neural stages and between scenes when NVIDIA's utility responds. A thermal interruption discards the active inference and releases the GPU after stopping the tool.

Procedural scenes use locally drawn landscapes with a camera push-in. Stable Diffusion produces 640×384 stills. The verified Wan profile produces 33 frames at 320×192 and 12 FPS. Real-ESRGAN and FFmpeg resize imagery, and RIFE computes intermediate frames. The export dimensions describe the encoded canvas. The **Models** dialog shows which local files are available. **Style prompt** saves project-wide camera, lighting, and art directions for generated scenes.

## Optional YouTube connection

The local studio works without an account. The separate YouTube window can connect using a Google Desktop OAuth client JSON for a project with the relevant YouTube APIs enabled. Tokens are protected by Windows DPAPI for the current user. The app asks you to preview and approve the specific export before it requests a private upload or a publishing schedule. Google applies its own project, channel, audit, quota, and disclosure rules. The live connection, uploads, scheduling, and analytics require an authorized channel and have not been tested with a Google account. The sample was kept in the workspace. [YouTube OAuth documentation](https://developers.google.com/youtube/data/guides/authentication)

## Development and verification

Run `build.ps1` from the workspace to compile both Windows executables using the Windows .NET Framework C# compiler. Core rendering requires FFmpeg and ffprobe with libx264 support. The optional portable tools and their model files live under `dependencies`. `restore_dependencies.ps1` reinstates the required Windows runtime files. The app uses Windows SAPI voices when installed and eSpeak NG as a fallback. The workspace includes the isolated eSpeak NG runtime for Arabic. `hardware_probe.py` checks the NVIDIA driver API using a small CUDA kernel. `fetch_weights.py` retrieves and verifies the optional model weights with HTTP range requests. The app itself makes no network requests.

`verify_studio.ps1` exercises the application through its Windows executable and GUI render path, inspects the exports, and checks reuse across dubbing and repeated rendering. `verify_export.ps1` counts decoded frames and checks duration, dimensions, and stream layout.

## Current scope

This portable build covers creating, editing, rendering, and previewing local single-project films with local models and imported media. It mixes narration with a synthesized score or imported music and exports scene-timed SRT, VTT, ASS, and embedded subtitle tracks. The current editor offers a storyboard grid and scene reordering. Production scheduling, advanced analytics and publishing management, lip sync, multi-speaker dialogue tracks, word-by-word captions, automatic speech transcription, and a multi-track visual timeline are pending. Export sizes through 2160p and durations through 30 minutes are selectable. Verify translations and character continuity before exporting.

## Dependencies and terms

- FFmpeg static Windows runtime. [Release](https://github.com/eugeneware/ffmpeg-static/releases/tag/b6.0)
- Stable Diffusion 1.5 weights use CreativeML Open RAIL-M. Review the model's use conditions for your project. [Weights and license](https://huggingface.co/second-state/stable-diffusion-v1-5-GGUF)
- Wan VACE model and derivatives. [Primary model](https://huggingface.co/Wan-AI/Wan2.1-VACE-1.3B) · [Quantized model](https://huggingface.co/moonbox-dev/Wan2.1-VACE-1.3B-GGUF) · [Companion assets](https://huggingface.co/off-grid-ai/Video-Companions-GGUF)
- Stable Diffusion and Wan use the stable-diffusion.cpp Vulkan runtime. [Runtime](https://github.com/leejet/stable-diffusion.cpp)
- Qwen 2.5 0.5B Instruct uses llama.cpp and the official Q4_K_M release. [Model terms](https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF) · [Runtime](https://github.com/ggml-org/llama.cpp/releases/tag/b13026)
- Dedicated local translation uses English–Arabic and English–German Argos packages with CTranslate2. Arabic and German translation uses English as an intermediate language. [Argos model index](https://github.com/argosopentech/argospm-index) · [CTranslate2](https://github.com/OpenNMT/CTranslate2)
- Local enhancement and speech tools. [RIFE](https://github.com/nihui/rife-ncnn-vulkan) · [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN) · [eSpeak NG](https://github.com/espeak-ng/espeak-ng)
- Voice terms depend on the selected speech engine and voice. Imported media retains its original rights and conditions.
