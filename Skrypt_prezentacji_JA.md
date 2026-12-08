# Skrypt wystąpienia: Green Screen / Chroma Key Remover (Języki Asemblerowe)

**Docelowy czas wystąpienia:** 8–10 minut (ok. 30–45 s na slajd + ok. 1,5–2 min pokaz na żywo)  
**Plik prezentacji:** `Prezentacja_GreenScreen_JA.pptx`  
**Aplikacja do dema:** `bin\x64\Release\GreenScreenApp.exe` (uruchamiana bezpośrednio z Eksploratora, bez Visual Studio)  
**Obrazy do dema:** `test_images\M_1920x1080_greenscreen.bmp`, `test_images\M_1920x1080_tlo.bmp` oraz `test_images\Edge_1001x703_*.bmp`

---

## Slajd 1 — Slajd tytułowy (~20 s)
**Na co wskazać:** tytuł projektu i podtytuł (`C++ /O2 vs MASM AVX2`).  
**Co mówić:**
> „Dzień dobry Państwu. Nazywam się Paweł Kłosek i chciałbym przedstawić mój projekt z przedmiotu Języki Asemblerowe: aplikację do usuwania zielonego tła z obrazu, czyli Green Screen / Chroma Key Remover. Projekt został zrealizowany w architekturze x64 jako aplikacja okienkowa w C# WinForms, która wywołuje i porównuje wydajnościowo dwie równoważne biblioteki DLL: wysokopoziomową w C++ skompilowaną z optymalizacją `/O2` oraz niskopoziomową napisaną w 64-bitowym asemblerze MASM z wykorzystaniem instrukcji wektorowych AVX2. Aplikacja wraz z obiema bibliotekami jest już w pełni działająca, więc w trakcie prezentacji pokażę również demo na żywo oraz rzeczywiste wyniki pomiarów czasowych.”

---

## Slajd 2 — Agenda (~20 s)
**Na co wskazać:** krótki ruch ręką/wskaźnikiem od punktu 01 do 06.  
**Co mówić:**
> „Przejdźmy krótko przez plan wystąpienia. Zacznę od kontekstu biznesowego i wymagań wydajnościowych stawianych algorytmom Chroma Key. Następnie omówię architekturę rozwiązania, układ danych 24-bit BGR oraz matematykę algorytmu i sposób jego zwektoryzowania w AVX2. Potem przedstawię interfejs aplikacji, zrobię krótki pokaz działania na żywo, a na koniec przeanalizuję rzeczywiste zależności czasowe dla 1 do 64 wątków oraz wyciągnę wnioski inżynierskie.”

---

## Slajd 3 — Kontekst biznesowy i potrzeba aplikacji (~40 s)
**Na co wskazać:** najpierw lewa kolumna (zastosowania), potem trzy kafelki po prawej: **`16,6 ms`**, **`74,65 MB`** i **`8 pikseli / krok`**.  
**Co mówić:**
> „Usuwanie zielonego tła to dziś standard nie tylko w studiach telewizyjnych, ale także w streamingu, e-learningu i wideokonferencjach. Z biznesowego i użytkowego punktu widzenia kluczowy jest tutaj czas reakcji — przy płynności 60 klatek na sekundę cały budżet na jedną klatkę wynosi zaledwie **16,6 milisekundy**, a w tym czasie trzeba jeszcze obraz zdekodować, przetworzyć i zakodować ponownie.  
> Proszę spojrzeć na prawą stronę slajdu: jedna klatka 4K w formacie 24-bit BGR to prawie 25 MB, czyli przy odczycie pierwszego planu, tła i zapisie wyniku procesor musi przerzucić przez pamięć RAM aż **74,65 MB** danych. Dlatego przetwarzanie piksel po pikselu jest nieefektywne, a wykorzystanie 256-bitowych rejestrów wektorowych AVX2 pozwala przetwarzać po **8 pikseli naraz**, bez instrukcji warunkowych.”

---

## Slajd 4 — Cel projektu i oczekiwany efekt (~35 s)
**Na co wskazać:** trzy kafelki przepływu (`Foreground → Background → Output`) i zielony pasek na dole.  
**Co mówić:**
> „Celem projektu było stworzenie aplikacji Windows x64, która rzetelnie porówna C++ z asemblerem na dokładnie tych samych danych. Założenia techniczne były rygorystyczne: pracujemy wyłącznie na surowych danych 24-bitowych BGR — bez sztucznego dodawania kanału alfa i bez rozbijania obrazu na osobne tablice R, G, B. Jeśli wczytane tło ma inny rozmiar niż obraz z green screenem, aplikacja automatycznie je skaluje przed rozpoczęciem pomiaru czasu.  
> Dodatkowo obie biblioteki muszą dawać wynik w **100% identyczny bit-w-bit**, co weryfikujemy poleceniem `FC /B` również dla szerokości niepodzielnych przez 4.”

---

## Slajd 5 — Architektura solucji i format 24-bit BGR (~45 s)
**Na co wskazać:** lewy schemat 3 projektów (`GreenScreenApp` → `P/Invoke` → `Cpp` i `Asm`), a po prawej wzór na **`stride`** oraz podział wierszy na wątki.  
**Co mówić:**
> „Solucja Visual Studio składa się z trzech projektów skonfigurowanych wyłącznie pod x64: aplikacji GUI w C# .NET 8 oraz dwóch natywnych bibliotek DLL podpiętych przez `P/Invoke` z konwencją `extern "C"`. Obie biblioteki kopiują się automatycznie obok pliku `.exe`, więc aplikacja działa samodzielnie poza środowiskiem Visual Studio.  
> Po prawej stronie widać dwa istotne detale pamięciowe. Po pierwsze, w 24-bitowym BMP każdy wiersz musi być wyrównany do 4 bajtów — stąd wzór na `stride`. Dla przykładu, przy szerokości 1001 pikseli mamy 3003 bajty pikseli i 1 bajt paddingu, którego algorytm nie narusza. Po drugie, przy podziale pracy na `1` do `64` wątków stosuję zrównoważony podział wierszy — pierwsze `remainder` wątków dostaje o jeden wiersz więcej. Każdy wątek pracuje na rozłącznym pasie pamięci, więc nie ma żadnych blokad ani wyścigów.”

---

## Slajd 6 — Matematyka pod spodem (~45 s)
**Na co wskazać:** główny wzór w granatowej ramce na górze, a następnie prawą kartę z dwoma wzorami z **`vpsubusb`**.  
**Co mówić:**
> „Jak wygląda matematyka pod spodem? Zamiast arytmetyki zmiennoprzecinkowej `float`, która mogłaby powodować różnice zaokrągleń między C++ a asemblerem, zastosowałem czysty model całkowitoliczbowy na bajtach `0..255`. Piksel uznajemy za zielone tło wtedy i tylko wtedy, gdy spełnione są dwa warunki jednocześnie: kanał zielony `G` jest co najmniej równy progowi `threshold`, oraz nadwyżka zieleni ponad maksimum z kanałów `R` i `B` przekracza `tolerance`.  
> Proszę zwrócić uwagę na prawą stronę — w AVX2 instrukcja porównania `vpcmpgtb` działa ze znakiem (`-128..127`), co jest pułapką dla bajtów bez znaku `0..255`. Rozwiązałem to bardzo elegancko za pomocą odejmowania z saturacją bez znaku `vpsubusb`: warunek `G >= threshold` jest równoważny temu, że `vpsubusb(threshold, G) == 0`, a warunek `diff > tolerance` temu, że `vpsubusb(diff, tolerance) != 0`. Dzięki temu nigdy nie dochodzi do przepełnienia i mamy 100% zgodności bit-w-bit w całym zakresie `0..255`.”

---

## Slajd 7 — Wektoryzacja AVX2 w MASM x64 (~50 s)
**Na co wskazać:** punkty 1–5 po lewej (szczególnie `vpshufb` i `vpblendvb`), a potem zielony box po prawej (ABI i `vzeroupper`).  
**Co mówić:**
> „To serce projektu — implementacja w 64-bitowym asemblerze MASM z rejestrami 256-bitowymi `YMM`. Ponieważ piksel ma 3 bajty, 32 bajty rejestru `YMM` nie dzielą się równo przez 3. Zastosowałem więc przetwarzanie po **8 pikseli, czyli 24 bajty w jednej iteracji**, dzieląc je na dwa 128-bitowe pasy po 4 piksele (po 12 bajtów) ładowane przez `vmovdqu` i `vinserti128` — bez używania wolnych instrukcji `PINSRB` czy `PEXTRB`.  
> Kluczowy trik jest w kroku drugim: za pomocą `vpshufb` i stałych masek w sekcji `.const` replikuję kanały B, G i R w miejscu trzy razy dla każdego piksela. Dzięki temu obliczona maska logiczna od razu pokrywa wszystkie 3 bajty każdego piksela i jedną instrukcją `vpblendvb` mieszam tło z pierwszym planem — całkowicie bez skoków warunkowych.  
> Aby nigdy nie wyjść poza bufor pamięci, pętla AVX2 działa dopóki w wierszu zostało co najmniej 28 bajtów, a ostatnie kilka pikseli domyka bezpieczna pętla ogonowa. Oczywiście zachowuję pełne Windows x64 ABI: odkładam nieulotne rejestry `RBX–R13` oraz `XMM6–XMM11` na 16-bajtowo wyrównany stos, nie używam żadnych zmiennych globalnych i na końcu wywołuję `vzeroupper`, aby uniknąć kary wydajnościowej przy powrocie do C#.”

---

## Slajd 8 — Prezentacja aplikacji: interfejs przetwarzania (~35 s)
**Na co wskazać:** 3 okna podglądu na zrzucie ekranu, potem przyciski, suwaki `Threshold`/`Tolerance`, przełącznik `C++`/`ASM` i wybór wątków.  
**Co mówić:**
> „Tak wygląda główne okno działającej aplikacji. U góry mamy trzy skalowalne podglądy: obraz wejściowy z green screenem, nowe tło oraz wynik po podmianie.  
> W dolnym panelu sterowania użytkownik może wczytać obrazy, regulować suwakami `Threshold` i `Tolerance`, przełączać się między biblioteką C++ `/O2` a ASM AVX2 oraz wybrać od 1 do 64 wątków — przy czym domyślnie aplikacja automatycznie wykrywa liczbę logicznych rdzeni procesora, u mnie jest to 16. Na dole wyświetla się precyzyjny czas samego przetwarzania mierzony przez `Stopwatch`, bez wliczania czasu odczytu z dysku ani rysowania kontrolek.”

---

## Slajd 9 — Prezentacja aplikacji: benchmark i weryfikacja bit-w-bit (~30 s)
**Na co wskazać:** tabela `DataGridView` z rzeczywistymi pomiarami, przycisk `Eksportuj do CSV` oraz zielony opis `FC /B` po prawej.  
**Co mówić:**
> „Druga zakładka to wbudowany moduł benchmarkowy. Jednym kliknięciem uruchamia serię dla 1, 2, 4, 8, 16, 32 i 64 wątków dla obu bibliotek. Zgodnie z dobrą praktyką pomiarową pierwsza iteracja to rozgrzewka nieuwzględniana w wyniku, a następnie uśredniamy 5 kolejnych pomiarów. Wyniki można wyeksportować bezpośrednio do pliku CSV. Również z poziomu GUI możemy jednym przyciskiem zweryfikować zgodność bit-w-bit obu bibliotek.”

---

## Slajd 10 — Status prac i DEMO NA ŻYWO (~1,5–2 min)
**Na co wskazać:** krótko potwierdzić 100% gotowości po lewej, po czym przełączyć się na pulpit (`Alt+Tab`) i uruchomić aplikację.  
**Co mówić przed przełączeniem:**
> „Wszystkie założenia projektu zostały zrealizowane w 100%. Przejdę teraz na chwilę do działającej aplikacji, żeby pokazać to na żywo.”

**Dokładna lista kliknięć podczas dema:**
1. Otwórz folder `bin\x64\Release\` i uruchom `GreenScreenApp.exe` (podkreśl: *„uruchamiam bezpośrednio z Eksploratora, poza Visual Studio, oba pliki DLL leżą obok EXE”*).
2. Kliknij **Wczytaj Greenscreen** → wybierz `test_images\M_1920x1080_greenscreen.bmp`.
3. Kliknij **Wczytaj Tło** → wybierz `test_images\M_1920x1080_tlo.bmp`.
4. Zaznacz **ASM x64 (AVX2)**, kliknij **Przetwórz** → wskaż wynik na 3. podglądzie i czas w ms (ok. `1 ms`).
5. **Trik z suwakiem `Threshold`:** wskaż ciemnozieloną kulę w prawym dolnym rogu — powiedz: *„Przy progu 100 ten ciemnozielony obiekt zostaje na pierwszym planie. Jeśli zjadę suwakiem Threshold poniżej 70 i kliknę Przetwórz — zostaje wycięty.”* (Potem cofnij `Threshold` na `100`).
6. Kliknij **Porównaj C++ vs ASM (Weryfikacja bit-w-bit)** → pokaż komunikat **`ZGODNOŚĆ 100% (0 różnic na 6 220 800 bajtów)`**.
7. *(Opcjonalnie, jeśli prowadzący poprosi o test paddingu)* Wczytaj `Edge_1001x703_greenscreen.bmp` i `Edge_1001x703_tlo.bmp` i ponownie kliknij **Porównaj C++ vs ASM** → `0 różnic`.
8. Przejdź na zakładkę **Benchmark (1–64 wątki)** i kliknij **Uruchom pełny benchmark** (trwa tylko ok. 2–3 sekundy dla Full HD!) → pokaż wypełnioną tabelę i przycisk **Eksportuj do CSV**.
9. Wróć do prezentacji (`Alt+Tab`) na Slajd 11.

---

## Slajd 11 — Zależności czasowe (1/3): 1 wątek dla S, M, L (~40 s)
**Na co wskazać:** słupki niebieskie (C++) vs zielone (ASM) oraz żółte etykiety przyspieszenia (`2,29×`, `2,33×`, `1,64×`).  
**Co mówić:**
> „Przejdźmy do analizy zależności czasowych z pełnych testów dla trzech zestawów danych: S (HD 720p), M (Full HD 1080p) i L (4K UHD).  
> Na tym wykresie widać czystą wydajność jednego wątku — czyli tam, gdzie najlepiej widać efekt samej wektoryzacji AVX2. W rozdzielczości HD asembler jest **2,29 razy szybszy** (0,51 ms wobec 1,16 ms w C++ `/O2`), a w Full HD **2,33 razy szybszy** (1,19 ms wobec 2,77 ms). W 4K średnia to 1,64× ze względu na pojedynczy systemowy skok czasu w jednej z 5 prób, natomiast mediana dla ASM to 4,76 ms, czyli ponad **2,1× szybciej** niż zoptymalizowany kod kompilatora MSVC `/O2`.”

---

## Slajd 12 — Zależności czasowe (2/3): Skalowalność 1–64 wątki (~45 s)
**Na co wskazać:** lewy wykres (Full HD) i prawy wykres (4K UHD) — pokaż stromy spadek między 1 a 4 wątkami oraz płaskie wypłaszczenie od 4 do 64 wątków.  
**Co mówić:**
> „Zobaczmy teraz, jak obie biblioteki skalują się od 1 do 64 wątków dla Full HD po lewej i 4K po prawej.  
> Między 1 a 4 wątkami obserwujemy bardzo wyraźne przyspieszenie — w Full HD schodzimy poniżej 1 milisekundy, a w 4K do około 4,1 milisekundy, co teoretycznie odpowiada ponad 240 klatkom na sekundę.  
> Co jednak najciekawsze: od 4 wątków w górę krzywe dla C++ i ASM zlewają się w płaskie plateau, a przy 32 i 64 wątkach czas przestaje spadać — a momentami nawet rośnie. Dlaczego tak się dzieje? Wyjaśnia to kolejny slajd.”

---

## Slajd 13 — Zależności czasowe (3/3): Tabela i analiza Memory Wall (~45 s)
**Na co wskazać:** wartości dla 4–16 wątków w tabeli po lewej, a potem punkty 1–3 w niebieskiej ramce po prawej.  
**Co mówić:**
> „Zjawisko, które przed chwilą zobaczyliśmy, to klasyczny **Memory Wall**, czyli bariera przepustowości pamięci RAM. Algorytm Chroma Key ma bardzo niską intensywność arytmetyczną — wykonuje zaledwie kilka operacji na piksel, ale w 4K musi przesłać przez pamięć prawie 75 MB danych. Czas ~4,1 ms oznacza efektywną przepustowość rzędu **18,2 GB/s**, co praktycznie wysyca magistralę pamięci.  
> Tutaj bardzo dobrze widać praktyczną przewagę asemblera AVX2: ponieważ jest ponad dwukrotnie szybszy na jednym wątku, potrafi wysycić pamięć RAM już przy **1–2 wątkach**, podczas gdy C++ potrzebuje do tego 4 wątków. W realnej aplikacji (np. podczas streamingu) oznacza to, że ASM zostawia więcej wolnych rdzeni dla enkodera wideo i interfejsu. Z kolei powyżej 16 wątków (liczby logicznych rdzeni mojego CPU) dochodzi narzut przełączania kontekstów i prawo Amdahla.”

---

## Slajd 14 — Podsumowanie i wnioski (~30 s)
**Na co wskazać:** 4 kafelki wniosków, a na koniec dolny pasek z podziękowaniem.  
**Co mówić:**
> „Podsumowując: udało się zbudować kompletną aplikację x64 w pełni zgodną ze specyfikacją, z zerową liczbą różnic bit-w-bit między C++ i MASM AVX2. Ręczna wektoryzacja 256-bitowa dała ponad dwukrotne przyspieszenie na pojedynczym wątku nawet względem flagi `/O2`, a testy wielowątkowe świetnie pokazały granicę wyznaczaną przez przepustowość pamięci RAM.  
> Jako naturalny kierunek dalszego rozwoju widzę dodanie miękkiego kluczowania krawędzi (tzw. alpha matting), redukcji zielonej poświaty (spill suppression) oraz podpięcie strumienia wideo na żywo z kamery.  
> Dziękuję bardzo za uwagę i chętnie odpowiem na Państwa pytania.”

---

## Ściągawka: Najczęstsze pytania prowadzących i gotowe odpowiedzi

1. **„Dlaczego użyłeś `vpsubusb` + `vpcmpeqb` zamiast `vpcmpgtb`?”**  
   *Odpowiedź:* W AVX2 `vpcmpgtb` porównuje bajty **ze znakiem** (`-128..127`), więc dla wartości `>= 128` dałoby błędny wynik (wymagałoby dodatkowego `vpxor` z `0x80`). Natomiast odejmowanie z saturacją bez znaku `vpsubusb` naturalnie obsługuje pełny zakres `0..255` i nigdy nie ulega przepełnieniu.

2. **„Jak poradziłeś sobie z 3 bajtami na piksel w 32-bajtowych rejestrach `YMM`?”**  
   *Odpowiedź:* Przetwarzam po 8 pikseli (24 bajty) na iterację: dolne 128 bitów `YMM` dostaje 4 piksele (12 B), górne 128 bitów kolejne 4 piksele (12 B) za pomocą `vmovdqu` + `vinserti128`. Dzięki temu `vpshufb` (który działa niezależnie w obu 128-bitowych połówkach) replikuje B, G i R w miejscu, bez użycia wolnych instrukcji `PINSRB`/`PEXTRB`.

3. **„Czy nie wychodzisz poza bufor na końcu wiersza, skoro ładujesz po 16 bajtów?”**  
   *Odpowiedź:* Nie — pętla główna AVX2 wykonuje się wyłącznie dopóki w bieżącym wierszu zostało co najmniej **28 bajtów** danych pikseli (`width * 3 - offset >= 28`). Ostatnie mniej niż 10 pikseli obsługuje bezpieczna pętla skalarna po 3 bajty, dzięki czemu nigdy nie czytamy poza bufor ani nie naruszamy bajtów paddingu.

4. **„Po co jest `vzeroupper` na końcu procedury ASM?”**  
   *Odpowiedź:* Przełącza stan procesora z 256-bitowego AVX z powrotem do czystego 128-bitowego SSE, eliminując kilkudziesięciocyklową karę wydajnościową (*AVX-SSE transition penalty*) po powrocie do kodu zarządzanego w C#/.NET.

5. **„Czy procedura ASM jest bezpieczna dla 64 wątków?”**  
   *Odpowiedź:* Tak — nie ma ani jednej modyfikowalnej zmiennej globalnej (w sekcji `.const` są tylko stałe maski read-only), każdy wątek operuje na rozłącznych wierszach obrazu, a wszystkie rejestry nieulotne (`RBX, RSI, RDI, R12, R13` oraz `XMM6–XMM11`) są zapisywane i odtwarzane ze stosu wyrównanego do 16 bajtów.

6. **„Dlaczego przy 16 czy 64 wątkach ASM nie jest już 2× szybszy od C++?”**  
   *Odpowiedź:* Bo algorytm jest ograniczony przepustowością pamięci RAM (*memory-bound*) — przy 4K przesyłamy 74,65 MB na klatkę i już 2–4 wątki wysycają magistralę (~18 GB/s). Zaletą ASM w tym trybie jest to, że osiąga pełną przepustowość przy mniejszej liczbie rdzeni.
