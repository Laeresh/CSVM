// One mip level of RGBA8 to BC1, BC3 or BC7 with bc7enc_rdo's encoders (MIT, LICENSE-bc7enc_rdo.txt).
// The other files here are bc7enc_rdo's own, from github.com/richgel999/bc7enc_rdo at b9438627e.
// Single-threaded: the game runs many levels side by side. Built by scripts/BuildCsvmBc.ps1.
#include <stdint.h>
#include <string.h>
#include <mutex>
#include "bc7enc.h"
#include "rgbcx.h"

#ifdef _WIN32
#define CSVM_EXPORT extern "C" __declspec(dllexport)
#else
#define CSVM_EXPORT extern "C" __attribute__((visibility("default")))
#endif

static std::once_flag g_init;

// format: 1 BC1, 3 BC3, 7 BC7. level: rgbcx 0..18 for BC1/BC3, bc7enc uber 0..4 for BC7.
// out holds ceil(w/4)*ceil(h/4) blocks of 8 (BC1) or 16 bytes. Returns 0, or -1 on a bad format.
CSVM_EXPORT int csvm_bc_encode(int format, int level, const uint8_t* rgba, int w, int h, uint8_t* out)
{
    std::call_once(g_init, [] { rgbcx::init(); bc7enc_compress_block_init(); });
    if (format != 1 && format != 3 && format != 7) return -1;
    bc7enc_compress_block_params p;
    bc7enc_compress_block_params_init(&p);
    p.m_uber_level = (uint32_t)level;
    int stride = format == 1 ? 8 : 16, bw = (w + 3) / 4, bh = (h + 3) / 4;
    uint8_t px[64];
    for (int by = 0; by < bh; by++)
        for (int bx = 0; bx < bw; bx++)
        {
            for (int y = 0; y < 4; y++)
            {
                int sy = by * 4 + y < h ? by * 4 + y : h - 1;
                for (int x = 0; x < 4; x++)
                {
                    int sx = bx * 4 + x < w ? bx * 4 + x : w - 1;
                    memcpy(px + (y * 4 + x) * 4, rgba + ((size_t)sy * w + sx) * 4, 4);
                }
            }
            uint8_t* dst = out + ((size_t)by * bw + bx) * stride;
            if (format == 1) rgbcx::encode_bc1(level, dst, px, true, false);
            else if (format == 3) rgbcx::encode_bc3(level, dst, px);
            else bc7enc_compress_block(dst, px, &p);
        }
    return 0;
}
