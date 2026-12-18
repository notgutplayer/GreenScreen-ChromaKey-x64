# Green Screen / Chroma Key Remover (x64 • C# + C++ /O2 + MASM AVX2)

[![Build & Verify (Release x64)](https://github.com/notgutplayer/GreenScreen-ChromaKey-x64/actions/workflows/ci.yml/badge.svg)](https://github.com/notgutplayer/GreenScreen-ChromaKey-x64/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%20x64-blue.svg)]()
[![.NET](https://img.shields.io/badge/.NET-8.0%20WinForms-512BD4.svg)]()
[![SIMD](https://img.shields.io/badge/SIMD-AVX2%20(256--bit%20YMM)-12985C.svg)]()

A high-performance **Windows x64** desktop application for real-time **Green Screen (Chroma Key)** background replacement on raw **24-bit BGR** image buffers, designed to benchmark and compare an optimizing C++ compiler (`MSVC /O2`) against a hand-written **64-bit MASM Assembly** implementation vectorized with **AVX2 (`YMM`, 256-bit)**.

---

## Key Engineering Highlights

- **100% Bit-Exact Output (`FC /B` = 0 differences):** Both `GreenScreenCpp.dll` and `GreenScreenAsm.dll` implement the exact same unsigned saturating integer algorithm, verified byte-for-byte across standard (`1920×1080`) and non-4-byte-aligned (`1001×703`) widths and edge thresholds (`0..255`).
- **Branchless 256-bit AVX2 Vectorization:** Processes **8 pixels (24 bytes) per loop iteration** directly on packed 24-bit `BGRBGR...` memory without converting to 32-bit BGRA, without planar `R[]/G[]/B[]` de-interleaving, and without slow `PINSRB`/`PEXTRB` instructions.
- **Full Windows x64 ABI & 64-Thread Safety:** Preserves all non-volatile GPRs (`RBX`, `RSI`, `RDI`, `R12`, `R13`) and `XMM6–XMM11` on a 16-byte-aligned stack, uses zero mutable global state (lock-free scaling from 1 to 64 threads), and emits `vzeroupper` before `ret` to avoid AVX-to-SSE transition penalties.
- **Built-in Automated Benchmarking & Verification:** Measures pure compute time via high-resolution `Stopwatch` (excluding file I/O and UI rendering), performs 1 warm-up + 5 timed runs across `{1, 2, 4, 8, 16, 32, 64}` threads, and exports CSV reports.

---

## Architecture

```mermaid
flowchart TD
    UI["GreenScreenApp (C# .NET 8 WinForms, x64)<br/>GUI, 24-bit BGR Conversion, Auto-Resize, Stopwatch, CSV Export"]
    MT["Thread Partitioner (Parallel.For, 1–64 Threads)<br/>Balanced Horizontal Row Slices (Lock-Free)"]
    PI["P/Invoke Layer (NativeMethods.cs)<br/>extern 'C' • Windows x64 ABI"]
    CPP["GreenScreenCpp.dll<br/>C++17 Reference (/O2 MaxSpeed)"]
    ASM["GreenScreenAsm.dll<br/>MASM x64 • AVX2 256-bit YMM (8 px/iter) + Scalar Tail"]

    UI --> MT
    MT --> PI
    PI --> CPP
    PI --> ASM
```

### Module Breakdown

| Module | Tech Stack | Responsibility |
|---|---|---|
| **`GreenScreenApp/`** | C# `.NET 8`, WinForms (`AllowUnsafeBlocks`) | Interactive GUI, 24-bit BGR `LockBits` extraction, bicubic background resizing, balanced multi-threaded row slicing (`1–64` threads), bit-exact verifier, and benchmark suite (`--verify` CLI mode for CI). |
| **`GreenScreenCpp/`** | C++17 (`v143`, `/O2`, LTCG) | Reference native DLL implementing the saturating integer Chroma Key kernel on raw 24-bit BGR buffers with 4-byte row stride alignment. |
| **`GreenScreenAsm/`** | MASM x64 (`ml64.exe`, AVX2) | Hand-optimized native DLL using 256-bit `YMM` registers (`vmovdqu`, `vinserti128`, `vpshufb`, `vpmaxub`, `vpsubusb`, `vpcmpeqb`, `vpandn`, `vpblendvb`) + safe scalar tail loop. |
| **`benchmarks/`** | CSV & PNG | Recorded S/M/L benchmark datasets (`1–64` threads) and GUI screenshots. |
| **`test_images/`** | 24-bit BMP | Ready-to-use test pairs for HD (`1280×720`), Full HD (`1920×1080`), and non-aligned edge width (`1001×703`, stride = `3004 B`). |

---

## Algorithm & AVX2 Pipeline

### Integer Chroma Key Model (24-bit BGR)
For each pixel `(B, G, R)` in `[0, 255]`, the pixel is replaced with the background pixel if and only if:

$$G \ge \text{threshold} \quad \land \quad \text{sat\_sub}_{u8}(G, \max(R, B)) > \text{tolerance}$$

- **`threshold` (`0–255`, default `100`):** Minimum green intensity — protects dark shadows and dark clothing from accidental keying.
- **`tolerance` (`0–255`, default `35`):** Required dominance of green over `max(R, B)` — protects neutral greys and whites.
- **Why unsigned saturating subtraction (`vpsubusb`)?** In AVX2, `vpcmpgtb` is *signed* (`-128..127`). Expressing both comparisons via unsigned saturation (`vpsubusb(threshold, G) == 0` and `vpsubusb(diff, tolerance) != 0`) avoids sign-bit bias, prevents underflow, and guarantees bit-exact parity with C++ across the entire `0..255` range.

### Packed 24-bit BGR in 256-bit `YMM` Registers
1. **Load 8 pixels (24 B):** Lower 128-bit lane loads pixels `0..3` (`fg[i..i+15]`); upper 128-bit lane loads pixels `4..7` (`fg[i+12..i+27]`) via `vmovdqu` + `vinserti128`.
2. **In-place channel broadcast:** `vpshufb` with read-only `.const` shuffle masks replicates each pixel's `B`, `G`, and `R` across its 3 byte lanes.
3. **Branchless mask & blend:** `vpmaxub` → `vpsubusb` → `vpcmpeqb` → `vpandn` produces a 3-byte-wide per-pixel mask directly usable by a single `vpblendvb` instruction.
4. **Safe boundary handling:** The AVX2 loop runs strictly while `remainingRowBytes >= 28` (guaranteeing zero out-of-bounds reads and untouched 4-byte BMP padding); the remaining `< 10` pixels are finalized by a scalar tail loop.

---

## Screenshots

### Main Processing Interface (Foreground • Background • Result)
![Main GUI](benchmarks/gui_main.png)

### Built-in Multithreaded Benchmark Module (1–64 Threads)
![Benchmark GUI](benchmarks/gui_benchmark.png)

> **Real-World Before / After Showcase (Optional):**  
> *Drop your own green-screen test photo pair here (e.g., `docs/before_after.png`) to showcase real camera footage alongside the synthetic studio test suite.*

---

## Performance Benchmarks

Measured on **Windows x64** (`16` logical CPU cores, `Release | x64`, `MSVC /O2` vs `MASM AVX2`). Each cell is the arithmetic mean of **5 timed runs** following **1 warm-up run**, measuring pure pixel processing time via `Stopwatch`:

| Dataset | Resolution | Transfer / Frame (FG+BG+OUT) | 1 Thread C++ `/O2` | 1 Thread ASM `AVX2` | 1T Speedup | Best Multi-Thread ASM | Est. Throughput |
|---|---|---:|---:|---:|---:|---:|---:|
| **S (HD)** | `1280×720` | `8.29 MB` | `1.163 ms` | `0.508 ms` | **2.29×** | `0.232 ms` (64T) | ~4,310 FPS |
| **M (Full HD)** | `1920×1080` | `18.66 MB` | `2.767 ms` | `1.190 ms` | **2.33×** | `0.938 ms` (16T) | ~1,066 FPS |
| **L (4K UHD)** | `3840×2160` | `74.65 MB` | `10.163 ms` | `6.191 ms` *(med. `4.76 ms`)* | **1.64×** *(med. **2.14×**)* | `4.192 ms` (16T) | ~238 FPS |

### Scaling Takeaways (Memory Wall Analysis)
- **Single-threaded compute:** Hand-written AVX2 delivers **~2.1×–2.3× speedup** over MSVC `/O2` by eliminating branch mispredictions and processing 8 pixels per cycle-efficient vector pass.
- **Multi-threaded plateau (4–16 threads):** Chroma Key has low arithmetic intensity (~few ops per byte) and high memory traffic (`74.65 MB` per 4K frame). Around `~4.1 ms` in 4K, both implementations saturate effective RAM bandwidth (~`18 GB/s` — **Memory Wall**). Notably, **ASM AVX2 saturates memory bandwidth using only 1–2 threads**, leaving remaining CPU cores free for video encoding or UI workloads.
- **Oversubscription (32–64 threads):** Exceeding the hardware thread count (16) introduces OS scheduling overhead with no further latency reduction.

Full raw measurements (all 5 runs per thread count) are available in [`benchmarks/`](benchmarks/).

---

## Build & Run

### Prerequisites
- **Windows 10 / 11 (x64)** with an **AVX2-capable CPU**
- **Visual Studio 2022** with the **Desktop development with C++** workload (includes `v143` toolset and `ml64.exe`)
- **.NET 8.0 SDK** (Windows Desktop)

### Option 1: Visual Studio 2022
1. Clone the repository:
   ```powershell
   git clone https://github.com/notgutplayer/GreenScreen-ChromaKey-x64.git
   cd GreenScreen-ChromaKey-x64
   ```
2. Open `GreenScreenProject.sln`.
3. Select configuration **`Release | x64`** and build (`Ctrl+Shift+B`).
4. Run `bin\x64\Release\GreenScreenApp.exe` (both `GreenScreenCpp.dll` and `GreenScreenAsm.dll` are automatically placed alongside the executable).

### Option 2: Command Line (Developer PowerShell for VS 2022)
```powershell
msbuild GreenScreenCpp\GreenScreenCpp.vcxproj /t:Rebuild /p:Configuration=Release /p:Platform=x64 /p:SolutionDir="$PWD\" /v:minimal
msbuild GreenScreenAsm\GreenScreenAsm.vcxproj /t:Rebuild /p:Configuration=Release /p:Platform=x64 /p:SolutionDir="$PWD\" /v:minimal
dotnet build GreenScreenApp\GreenScreenApp.csproj -c Release -p:Platform=x64

# Launch GUI
.\bin\x64\Release\GreenScreenApp.exe
```

### Automated Bit-Exact Verification (CLI)
```powershell
.\bin\x64\Release\GreenScreenApp.exe --verify ".\verify_out"
fc /b .\verify_out\out_cpp_1920x1080.bmp .\verify_out\out_asm_1920x1080.bmp
fc /b .\verify_out\out_cpp_1001x703.bmp .\verify_out\out_asm_1001x703.bmp
```

---

## License

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for details.
