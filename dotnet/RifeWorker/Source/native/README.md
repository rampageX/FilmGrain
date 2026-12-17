# Native bridge

- nvEncodeAPI.h: exact FFmpeg/nv-codec-headers tag n12.2.72.0, blob SHA 5dfec5207f3af11c8040b72b1f39008ff968cd92.
- Source: https://github.com/FFmpeg/nv-codec-headers/blob/n12.2.72.0/include/ffnvcodec/nvEncodeAPI.h
- The header includes its own MIT-style notice. No NVIDIA driver, TensorRT binary, FFmpeg binary, model, CUDA library or upstream application binary is redistributed.
- At runtime, the bridge loads nvEncodeAPI64.dll from Windows System32 (the user's installed NVIDIA driver).
- Build: x64 MinGW-w64 GCC/UCRT64, C++17. The root PowerShell launcher compiles into a temporary directory and removes it afterward.
- SDK guide: https://docs.nvidia.com/video-technologies/video-codec-sdk/12.2/pdf/NVENC_VideoEncoder_API_ProgGuide.pdf
