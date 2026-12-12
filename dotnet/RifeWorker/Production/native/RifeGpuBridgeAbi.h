/* FGS RIFE GPU filter bridge v1. Fixed-width C ABI; no FFmpeg/CLR objects cross
 * the DLL boundary. The named-pipe protocol carries only these metadata values
 * and duplicated D3D11 handles, never pixel bytes. MIT (FGS). */
#ifndef FGS_RIFE_GPU_BRIDGE_ABI_H
#define FGS_RIFE_GPU_BRIDGE_ABI_H
#include <stdint.h>
#define FGS_RIFE_GPU_ABI 1u
typedef struct FgsRifeGpuConfig {
    uint32_t version, size, width, height, depth;
    uint32_t matrix, primaries, transfer, full;
    uint32_t tb_num, tb_den, src_num, src_den, dst_num, dst_den;
} FgsRifeGpuConfig;
enum FgsRifeGpuMessageType {
    FGS_RIFE_NEED=1, FGS_RIFE_INPUT=2, FGS_RIFE_EOF=3,
    FGS_RIFE_OUTPUT=4, FGS_RIFE_ACK=5, FGS_RIFE_DONE=6
};
typedef struct FgsRifeGpuMessage {
    uint32_t type, reserved;
    int64_t a, b, c;
} FgsRifeGpuMessage;
typedef int (*FgsRifeGpuOpen)(void *cuda_ctx, void *cuda_stream, const FgsRifeGpuConfig *config, void **out);
typedef int (*FgsRifeGpuNext)(void *handle, FgsRifeGpuMessage *message);
typedef int (*FgsRifeGpuPush)(void *handle, const void *y, int yp, const void *uv, int uvp, int64_t pts, int64_t duration);
typedef int (*FgsRifeGpuPull)(void *handle, void *y, int yp, void *uv, int uvp);
typedef int (*FgsRifeGpuEof)(void *handle);
typedef void (*FgsRifeGpuClose)(void *handle);
typedef const char *(*FgsRifeGpuError)(void);
#endif
