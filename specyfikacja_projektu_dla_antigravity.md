# Specyfikacja Projektu: Green Screen / Chroma Key Remover (x64, C# WinForms + C++ DLL + MASM AVX2 DLL)

Ten dokument stanowi kompletną instrukcję implementacyjną dla agenta AI (Google Antigravity). Celem jest zbudowanie aplikacji okienkowej **x64** na system Windows, realizującej usuwanie zielonego tła (Chroma Key) i podmianę go na drugi obraz, wraz z modułem porównywania wydajności dwóch bibliotek DLL: wysokopoziomowej (C++) oraz niskopoziomowej (ASM x64 z wektoryzacją AVX2).

---

## 1. Architektura Rozwiązania (Visual Studio Solution, wyłącznie x64)

Utwórz jedną solucję Visual Studio (`GreenScreenProject.sln`) skonfigurowaną wyłącznie pod platformę **x64** z trzema projektami:

1. **`GreenScreenApp` (C# .NET 8 / .NET Framework 4.8 – Windows Forms, `x64`, `AllowUnsafeBlocks = true`)**
   - Graficzny interfejs użytkownika (GUI).
   - Wczytywanie i konwersja obrazów wejściowych do formatu 24-bitowego `PixelFormat.Format24bppRgb` (`BGRBGR...` z paddingiem wiersza do 4 bajtów).
   - Zarządzanie wielowątkowością (1–64 wątki), wywoływanie bibliotek DLL przez `P/Invoke` (`DllImport`) oraz moduł benchmarków.
2. **`GreenScreenCpp` (C++ Dynamic-Link Library `.dll`, `x64`)**
   - Biblioteka referencyjna w języku C++.
   - Tryb **Release** musi mieć włączone optymalizacje kompilatora **`/O2`** (lub `/Ox`).
3. **`GreenScreenAsm` (MASM `ml64.exe` Dynamic-Link Library `.dll`, `x64`)**
   - Biblioteka zoptymalizowana w 64-bitowym asemblerze (MASM) z wykorzystaniem instrukcji wektorowych **AVX2 (`YMM`, 256-bit)**.

### Zasada niezależności ścieżek (Deployment)
- **ZAKAZ** wpisywania ścieżek do plików `.dll` na sztywno!
- Skonfiguruj zdarzenia Post-Build (lub Project Dependencies), aby `GreenScreenCpp.dll` oraz `GreenScreenAsm.dll` były automatycznie kopiowane do katalogu wyjściowego `GreenScreenApp.exe` (np. `bin\x64\Release\`).
- Aplikacja musi uruchamiać się poprawnie również bezpośrednio z eksploratora plików (poza środowiskiem Visual Studio).

---

## 2. Format Danych Obrazowych (24-bit BMP, `BGRBGR...`)

- Przetwarzamy wyłącznie **surowe 24-bitowe dane `BGRBGRBGR...`** (3 bajty na piksel: `B` = bajt 0, `G` = bajt 1, `R` = bajt 2).
- **NIE** dodajemy sztucznego kanału alfa (32-bit BGRA) i **NIE** rozdzielamy obrazu na osobne tablice `R[]`, `G[]`, `B[]` w pamięci RAM.
- **Wyrównanie wiersza (Stride / Padding 4B):**
  - Każdy wiersz w 24-bitowym BMP jest wyrównany w pamięci do wielokrotności 4 bajtów:
    $$\text{stride} = \left\lfloor \frac{\text{width} \cdot 3 + 3}{4} \right\rfloor \cdot 4$$
  - Algorytm musi iterować po wierszach z krokiem `stride`, a bajty paddingu na końcu wiersza pozostawić nienaruszone (lub wyzerowane identycznie w obu bibliotekach).
- Oba obrazy wejściowe (pierwszy plan z greenscreenem oraz nowe tło) muszą mieć identyczne wymiary (`width` x `height`). Jeśli wczytane tło ma inny rozmiar, GUI powinno je przeskalować do wymiarów obrazu głównego przed uruchomieniem pomiaru czasu.

---

## 3. Algorytm Chroma Key (Arytmetyka Całkowitoliczbowa – 100% Zgodność Bit-w-Bit)

Aby uniknąć różnic zaokrągleń zmiennoprzecinkowych oraz spełnić wymóg używania typów `byte`/`int` zamiast `float`, stosujemy czysty, szybki model całkowitoliczbowy dla każdego piksela `(B, G, R)` z zakresu `[0, 255]`:

### Parametry z suwaków GUI:
- **`threshold`** (`int`, zakres `0..255`, domyślnie np. `100`): **Próg zieleni** – minimalna jasność kanału zielonego $G$, aby piksel mógł zostać uznany za tło.
- **`tolerance`** (`int`, zakres `0..255`, domyślnie np. `35`): **Tolerancja zieleni** – o ile kanał zielony $G$ musi przewyższać maksymalną wartość spośród kanałów $R$ i $B$.

### Warunek uznania piksela za zielone tło:
Piksel `(B, G, R)` jest traktowany jako zielone tło wtedy i tylko wtedy, gdy spełnione są oba warunki jednocześnie:
$$G \ge \text{threshold} \quad \land \quad G > \max(R, B) + \text{tolerance}$$

*(Uwaga na przepełnienie bajtowe: porównanie wykonujemy na 16-bitowych liczbach ze znakiem `int16` lub z saturacją bez znaku `uint8`! Wersja z saturacją bez znaku: `G >= threshold` oraz `G - max(R, B) > tolerance` przy odejmowaniu z saturacją `vpsubusb` – jest idealna pod AVX2 i nigdy nie powoduje przepełnienia!)*

### Wynik dla piksela:
- Jeśli warunek jest **prawdziwy** (zielone tło): przepisujemy piksel `(B_bg, G_bg, R_bg)` z obrazu nowego tła do bufora wyjściowego.
- Jeśli warunek jest **fałszywy** (obiekt): przepisujemy piksel `(B_fg, G_fg, R_fg)` z obrazu pierwszego planu do bufora wyjściowego.

> **KRYTYCZNE:** Zarówno `GreenScreenCpp.dll`, jak i `GreenScreenAsm.dll` muszą implementować **dokładnie ten sam warunek** (odejmowanie z saturacją `sat_sub(G, max(R, B)) > tolerance` oraz `G >= threshold`). Pliki wyjściowe `.bmp` z obu bibliotek muszą być identyczne co do bajtu (weryfikacja: `FC /B out_cpp.bmp out_asm.bmp`).

---

## 4. Interfejs Funkcji DLL i Konwencja Wywołań (Windows x64 ABI)

Obie biblioteki eksportują identyczną funkcję z konwencją C (`extern "C"`):

```cpp
// Sygnatura w C++ i odpowiednik P/Invoke w C#
extern "C" __declspec(dllexport) void ProcessGreenScreen(
    const uint8_t* fgData,   // RCX: wskaźnik na początek pasa obrazu pierwszego planu (BGR)
    const uint8_t* bgData,   // RDX: wskaźnik na początek pasa obrazu nowego tła (BGR)
    uint8_t* outData,        // R8:  wskaźnik na początek pasa obrazu wyjściowego (BGR)
    int width,               // R9D: szerokość obrazu w pikselach
    int rows,                // [RSP + 40]: liczba wierszy przypisana do tego wątku
    int stride,              // [RSP + 48]: długość wiersza w bajtach (wyrównana do 4B)
    int threshold,           // [RSP + 56]: próg zieleni (0..255)
    int tolerance            // [RSP + 64]: tolerancja zieleni (0..255)
);
```

### Twarde reguły dla `GreenScreenAsm.dll` (MASM x64):
1. **Zachowanie rejestrów nieulotnych (Non-volatile):**
   - Jeśli procedura używa rejestrów `RBX`, `RBP`, `RDI`, `RSI`, `R12`–`R15` lub `XMM6`–`XMM15`, **MUSI** je zapisać na stosie w prologu i odtworzyć w epilogu (pamiętając o 16-bajtowym wyrównaniu stosu). Ich niezachowanie powoduje losowe błędy w trybie Release!
2. **Brak zmiennych globalnych:**
   - Procedura będzie wywoływana jednocześnie przez nawet 64 wątki. Żadnych modyfikowalnych zmiennych globalnych w sekcji `.data` – wyłącznie rejestry, stałe w `.const` (read-only) lub pamięć lokalna na stosie.
3. **Instrukcje wektorowe AVX2 (`YMM`):**
   - Przetwarzaj dane w paczkach (np. po **8 pikseli = 24 bajty** lub **16 pikseli = 48 bajtów** lub **32 piksele = 96 bajtów** w pętli głównej), z bezpieczną pętlą ogonową (scalar/SSE tail) dla pozostałych pikseli na końcu wiersza, aby nie wyjść poza bufor pamięci.
   - **ZAKAZ** używania wolnych instrukcji `PINSRB` / `PEXTRB`.
   - Preferowane instrukcje AVX2: `vmovdqu`, `vpshufb`, `vpmaxub`, `vpsubusb`, `vpcmpgtb` / `vpcmpeqb`, `vpand`, `vpblendvb` (lub `vpand` + `vpandn` + `vpor`), zaawansowane tryby adresowania `[base + index*scale + disp]`.
   - **Obowiązkowe `vzeroupper`** przed instrukcją `ret`, aby uniknąć kary wydajnościowej za przejście AVX $\to$ SSE po powrocie do C#.

---

## 5. Wielowątkowość (1–64 wątki) i Moduł Benchmarkowy

### Podział pracy na wątki (C#):
- Domyślna liczba wątków ustawiana przy starcie programu: `Environment.ProcessorCount`.
- Zakres wyboru w GUI: od `1` do `64` (oraz szybki wybór standardowych konfiguracji: `1, 2, 4, 8, 16, 32, 64`).
- **Zrównoważony podział wierszy** (gdy `height` nie dzieli się równo przez `threadCount`):
  ```csharp
  int baseRows = height / threadCount;
  int remainder = height % threadCount;
  // Pierwsze 'remainder' wątków dostaje (baseRows + 1) wierszy, pozostałe dostają baseRows.
  ```
- Każdy wątek wywołuje `ProcessGreenScreen` z przesuniętymi wskaźnikami `fgPtr + startRow * stride`, `bgPtr + startRow * stride`, `outPtr + startRow * stride`.
- Użyj `Parallel.For` (z `MaxDegreeOfParallelism = threadCount`) lub jawnej tablicy `Thread[]` / `Task[]`, tak aby czas narzutu tworzenia wątków był minimalny i powtarzalny.
- Pomiar czasu obejmuje **wyłącznie etap przetwarzania obrazu** (bez czasu wczytywania pliku z dysku i bez odświeżania kontrolek GUI), mierzony przy użyciu `System.Diagnostics.Stopwatch` z wysoką rozdzielczością (wynik w milisekundach `ms` z 3 miejscami po przecinku).

### Automatyczny moduł testowy (Benchmark S, M, L):
- Dodaj w GUI przycisk **"Uruchom pełny benchmark (1..64 wątki)"**, który dla załadowanej pary obrazów:
  1. Dla obu bibliotek (`C++` oraz `ASM`) i dla każdej liczby wątków z listy `{1, 2, 4, 8, 16, 32, 64}`:
  2. Wykonuje **1 wywołanie rozgrzewkowe** (nie wliczane do średniej).
  3. Wykonuje **5 kolejnych wywołań pomiarowych** i oblicza ich średnią arytmetyczną.
  4. Wyświetla wyniki w tabeli (`DataGridView`) oraz umożliwia ich eksport do pliku `.csv` (gotowego do wygenerowania wykresów w Excelu/raporcie).

---

## 6. Interfejs Użytkownika (C# Windows Forms)

Okno główne powinno być czytelne, responsywne i zawierać:
1. **Panel podglądu (3 kontrolki `PictureBox` z `SizeMode = Zoom`):**
   - Obraz z greenscreenem (Foreground)
   - Obraz nowego tła (Background)
   - Obraz wynikowy (Result)
2. **Panel sterowania:**
   - Przyciski: *Wczytaj Greenscreen*, *Wczytaj Tło*, *Zapisz Wynik (.bmp)*, *Przetwórz*, *Porównaj C++ vs ASM (Weryfikacja bit-w-bit)*.
   - Wybór biblioteki: RadioButton `C++ (Release /O2)` vs `ASM x64 (AVX2)`.
   - Suwak **Próg zieleni (`Threshold`)**: `0–255` z etykietą bieżącej wartości.
   - Suwak **Tolerancja zieleni (`Tolerance`)**: `0–255` z etykietą bieżącej wartości.
   - Suwak / NumericUpDown **Liczba wątków**: `1–64` (domyślnie `Environment.ProcessorCount`).
   - Etykieta z czasem ostatniego przetwarzania (w `ms`).
3. **Zakładka / Panel Benchmark:**
   - Przycisk uruchamiający serię `1, 2, 4, 8, 16, 32, 64` wątków dla obu DLL (średnia z 5 prób po rozgrzewce).
   - Tabela wyników + przycisk *Eksportuj do CSV*.

---

## 7. Checklist Weryfikacyjna (Definition of Done)

Przed uznaniem projektu za ukończony agent musi zweryfikować:
- [ ] Projekt kompiluje się bez błędów w konfiguracji **Release | x64** (C++ z `/O2`, ASM z `ml64.exe`).
- [ ] Pliki `.dll` kopiują się automatycznie obok `.exe` (brak ścieżek absolutnych).
- [ ] Test wbudowany w GUI oraz polecenie `FC /B out_cpp.bmp out_asm.bmp` zwracają **0 różnic** dla obrazów o szerokości podzielnej i niepodzielnej przez 4 (np. 1920x1080 oraz 1001x703).
- [ ] W kodzie ASM użyte są rejestry `YMM` (AVX2), zachowane są rejestry nieulotne, nie ma zmiennych globalnych, a na końcu procedury wywoływane jest `vzeroupper`.
- [ ] Benchmark działa dla `1, 2, 4, 8, 16, 32, 64` wątków i zapisuje wyniki do `.csv`.