#include <cstdint>
#include <algorithm>

extern "C" __declspec(dllexport) void ProcessGreenScreen(
    const uint8_t* fgData,
    const uint8_t* bgData,
    uint8_t* outData,
    int width,
    int rows,
    int stride,
    int threshold,
    int tolerance)
{
    if (!fgData || !bgData || !outData || width <= 0 || rows <= 0 || stride < width * 3)
        return;

    const uint8_t thresh = static_cast<uint8_t>(std::clamp(threshold, 0, 255));
    const uint8_t tol = static_cast<uint8_t>(std::clamp(tolerance, 0, 255));

    for (int y = 0; y < rows; ++y)
    {
        const uint8_t* fgRow = fgData + static_cast<size_t>(y) * stride;
        const uint8_t* bgRow = bgData + static_cast<size_t>(y) * stride;
        uint8_t* outRow = outData + static_cast<size_t>(y) * stride;

        for (int x = 0; x < width; ++x)
        {
            const size_t idx = static_cast<size_t>(x) * 3;
            const uint8_t b = fgRow[idx];
            const uint8_t g = fgRow[idx + 1];
            const uint8_t r = fgRow[idx + 2];

            const uint8_t maxRB = (r > b) ? r : b;
            // Unsigned saturating subtraction: sat_sub(G, max(R, B))
            const uint8_t diff = (g > maxRB) ? static_cast<uint8_t>(g - maxRB) : 0;

            if (g >= thresh && diff > tol)
            {
                outRow[idx] = bgRow[idx];
                outRow[idx + 1] = bgRow[idx + 1];
                outRow[idx + 2] = bgRow[idx + 2];
            }
            else
            {
                outRow[idx] = b;
                outRow[idx + 1] = g;
                outRow[idx + 2] = r;
            }
        }
    }
}
