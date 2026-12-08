# Green Screen / Chroma Key Remover (x64 • C# WinForms + C++ /O2 + MASM AVX2)

Aplikacja okienkowa **Windows x64** realizująca usuwanie zielonego tła (Chroma Key) i podmianę go na drugi obraz na surowych danych **24-bit BGR**, wraz z modułem porównywania wydajności dwóch równoważnych bibliotek DLL:
- **`GreenScreenCpp.dll`** — referencyjna biblioteka w C++17 (`Release /O2`),
- **`GreenScreenAsm.dll`** — zoptymalizowana biblioteka w 64-bitowym asemblerze **MASM (`ml64.exe`)** z wektoryzacją **AVX2 (`YMM`, 256-bit)**.

Projekt zrealizowany na przedmiot **Języki Asemblerowe** (Politechnika Śląska, Katedra Grafiki, Wizji Komputerowej i Systemów Cyfrowych, RAu6).

## Architektura solucji (`GreenScreenProject.sln`, wyłącznie `x64`)
1. **`GreenScreenApp`** (C# `.NET 8` WinForms, `x64`, `AllowUnsafeBlocks = true`)
   - 3 podglądy (`Foreground`, `Background`, `Result`), suwaki `Threshold` i `Tolerance` (`0–255`), wybór biblioteki (`C++` vs `ASM`), wybór liczby wątków (`1–64`, domyślnie `Environment.ProcessorCount`).
   - Weryfikacja zgodności bit-w-bit oraz wbudowany moduł benchmarków (`1, 2, 4, 8, 16, 32, 64` wątki; 1 rozgrzewka + średnia z 5 pomiarów `Stopwatch`) z eksportem do `.csv`.
2. **`GreenScreenCpp`** (C++ DLL, `x64`, `/O2`)
   - Czysty model całkowitoliczbowy bez `float` na 24-bitowych buforach BGR z obsługą paddingu wiersza (`stride = ((width * 3 + 3) / 4) * 4`).
3. **`GreenScreenAsm`** (MASM x64 DLL, `AVX2`)
   - Pętla główna AVX2 przetwarzająca **8 pikseli (24 bajty)** na iterację (`vmovdqu`, `vinserti128`, `vpshufb`, `vpmaxub`, `vpsubusb`, `vpcmpeqb`, `vpandn`, `vpblendvb` — bez `PINSRB`/`PEXTRB`), bezpieczna pętla ogonowa, pełne zachowanie rejestrów nieulotnych (`RBX, RSI, RDI, R12, R13`, `XMM6–XMM11`), brak zmiennych globalnych oraz `vzeroupper` przed `ret`.

## Algorytm (100% zgodność bit-w-bit)
Dla każdego piksela `(B, G, R)` z zakresu `[0, 255]`:
```text
isGreen = (G >= threshold) && (sat_sub_u8(G, max(R, B)) > tolerance)
```
Weryfikacja poleceniem `FC /B` zwraca **0 różnic** między wyjściem C++ i ASM dla obrazów o szerokości podzielnej (`1920×1080`) i niepodzielnej przez 4 (`1001×703`).

## Wyniki benchmarków (CPU 16 wątków logicznych, Release | x64)
| Zestaw | Rozdzielczość | 1 wątek C++ `/O2` | 1 wątek ASM `AVX2` | Przyspieszenie (1T) | 16 wątków ASM |
|---|---|---:|---:|---:|---:|
| **S** | `1280×720` | `1.163 ms` | `0.508 ms` | **2.29×** | `0.358 ms` |
| **M** | `1920×1080` | `2.767 ms` | `1.190 ms` | **2.33×** | `0.938 ms` |
| **L** | `3840×2160` | `10.163 ms` | `6.191 ms` (med. `4.76 ms`) | **1.64×** (med. **2.14×**) | `4.192 ms` |

Pełne dane znajdują się w folderze `benchmarks/`.

## Budowanie i uruchamianie
1. Otwórz `GreenScreenProject.sln` w **Visual Studio 2022** (z pakietem Desktop C++ i `.NET 8 SDK`).
2. Wybierz konfigurację **`Release | x64`** i zbuduj solucję (`Ctrl+Shift+B`).
3. Pliki `GreenScreenApp.exe`, `GreenScreenCpp.dll` i `GreenScreenAsm.dll` trafią razem do `bin\x64\Release\`.
4. Do szybkiego testu użyj przykładowych par obrazów z katalogu `test_images/`.
