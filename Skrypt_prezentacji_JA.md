# Skrypt wystąpienia: Green Screen / Chroma Key Remover (Języki Asemblerowe)

**Styl:** naturalny, swobodny, biznesowo-techniczny (bez „łamania języka” na nazwach instrukcji asemblerowych).  
**Docelowy czas:** 8–10 minut (ok. 30–40 s na slajd + ok. 1,5 min pokaz na żywo).  
**Aplikacja do dema:** `bin\x64\Release\GreenScreenApp.exe`  
**Obrazy do dema:** `test_images\M_1920x1080_greenscreen.bmp` i `test_images\M_1920x1080_tlo.bmp`

---

## Slajd 1 — Slajd tytułowy (~20 s)
**Na co wskazać:** tytuł projektu.  
**Co mówić:**
> „Dzień dobry. Nazywam się Paweł Kłosek i przedstawię mój projekt z Języków Asemblerowych — aplikację do usuwania zielonego tła z obrazu, czyli Green Screen / Chroma Key Remover. Program napisałem w C# jako aplikację okienkową na Windowsa, a samo przetwarzanie obrazu realizują dwie zamienne biblioteki: jedna w C++, a druga w 64-bitowym Asemblerze z wektoryzacją AVX2. Ponieważ całość już działa, pokażę dziś również krótkie demo i realne wyniki czasowe.”

---

## Slajd 2 — Agenda (~15 s)
**Na co wskazać:** szybkie przejście wzrokiem/ręką po 6 punktach.  
**Co mówić:**
> „Na początek krótko opowiem, po co w ogóle taka aplikacja i jakie są wymagania wydajnościowe. Potem pokażę architekturę projektu i ogólną zasadę działania algorytmu — zarówno matematykę, jak i pomysł na przyspieszenie w Asemblerze. Następnie omówię interfejs, uruchomię aplikację na żywo, a na koniec porównamy czasy wykonania i wyciągniemy wnioski.”

---

## Slajd 3 — Kontekst biznesowy i potrzeba aplikacji (~35 s)
**Na co wskazać:** kafelki po prawej: **`16,6 ms`**, **`74,65 MB`** i **`8 pikseli naraz`**.  
**Co mówić:**
> „Usuwanie zielonego tła kojarzy się głównie ze studiem telewizyjnym, ale dziś używa się go codziennie w streamingu, na wideokonferencjach czy w materiałach edukacyjnych. Z punktu widzenia użytkownika kluczowa jest płynność — przy 60 klatkach na sekundę mamy tylko **16,6 milisekundy** na całą klatkę, więc sama podmiana tła powinna zająć co najwyżej kilka milisekund.  
> W rozdzielczości 4K jedna klatka to aż **74,65 MB** danych przesyłanych przez pamięć — bo czytamy pierwszy plan, czytamy nowe tło i zapisujemy wynik. Dlatego klasyczne sprawdzanie piksel po pikselu jest wolne, a wykorzystanie instrukcji wektorowych w Asemblerze pozwala przetwarzać po **8 pikseli naraz**.”

---

## Slajd 4 — Cel projektu i oczekiwany efekt (~30 s)
**Na co wskazać:** trzy kroki przepływu (`Pierwszy plan → Nowe tło → Gotowy obraz`).  
**Co mówić:**
> „Celem projektu było stworzenie wygodnej aplikacji, która pozwala podmienić zielone tło i rzetelnie zmierzyć różnicę między C++ a Asemblerem. Użytkownik wczytuje dwa zdjęcia — jeśli nowe tło ma inny rozmiar, program sam je dopasowuje przed pomiarem czasu. Pracujemy bezpośrednio na surowych, 24-bitowych danych obrazu, bez niepotrzebnego przerabiania formatu, a obie biblioteki muszą dawać dokładnie taki sam wynik.”

---

## Slajd 5 — Budowa aplikacji i podział pracy na wątki (~35 s)
**Na co wskazać:** schemat 3 projektów po lewej (`GreenScreenApp` → `Cpp` i `Asm`), a potem prawy dolny kafelek o podziale na wątki.  
**Co mówić:**
> „Projekt składa się z trzech części w jednej solucji Visual Studio. Główna aplikacja w C# odpowiada za interfejs, wczytywanie plików, wielowątkowość i pomiary czasu. Pod spodem wywołuje jedną z dwóch bibliotek DLL — albo zoptymalizowaną wersję w C++, albo wersję w Asemblerze. Obie biblioteki kopiują się automatycznie obok pliku wykonywalnego, więc program można uruchomić z dowolnego folderu, bez Visual Studio.  
> Jeśli chodzi o wielowątkowość — obraz dzielimy na równe poziome pasy pomiędzy wybraną liczbę wątków, od 1 do 64. Każdy wątek pracuje na swoim fragmencie obrazu, więc nie wchodzą sobie w drogę i nie potrzebują blokad.”

---

## Slajd 6 — Matematyka wykrywania zielonego tła (~40 s)
**Na co wskazać:** granatowa ramka na górze z dwoma warunkami oraz opisy dwóch suwaków po lewej.  
**Co mówić:**
> „Jak działa sam algorytm? Zamiast skomplikowanych przeliczeń na ułamkach, zastosowałem bardzo prosty i szybki model na zwykłych liczbach całkowitych od 0 do 255. Piksel uznajemy za zielone tło, jeśli spełnia dwa warunki naraz:  
> po pierwsze — kanał zielony musi być wystarczająco jasny, czyli powyżej progu `Threshold`. To chroni ciemne ubrania i cienie przed przypadkowym wycięciem.  
> Po drugie — zieleń musi wyraźnie przeważać nad czerwienią i niebieskim o wartość suwaka `Tolerance`. To z kolei chroni białe i szare elementy, gdzie wszystkie trzy kolory są do siebie zbliżone.  
> Dzięki temu, że liczymy na zwykłych liczbach całkowitych, nie ma różnic zaokrągleń — C++ i Asembler dają w stu procentach identyczny obraz.”

---

## Slajd 7 — Jak Asembler (AVX2) przyspiesza przetwarzanie? (~40 s)
**Na co wskazać:** porównanie „1 piksel naraz” vs „8 pikseli jednocześnie” po lewej oraz zielony kafelek o wielowątkowości po prawej.  
**Co mówić:**
> „Skąd w ogóle bierze się przyspieszenie w Asemblerze? W klasycznym podejściu procesor bierze jeden piksel, robi zwykłego `if`-a i decyduje, czy wstawić tło, czy obiekt. Przy obrazie Full HD to ponad dwa miliony takich sprawdzeń.  
> W mojej bibliotece asemblerowej wykorzystałem szerokie, 256-bitowe rejestry wektorowe AVX2. Dzięki temu w jednym kroku pobieram i przetwarzam **8 pikseli jednocześnie**. Zamiast instrukcji warunkowych `if/else` procesor tworzy maskę bitową i jednym ruchem łączy piksele z tła i pierwszego planu. Ostatnie kilka pikseli na końcu wiersza bezpiecznie domyka krótka pętla końcowa, a sam kod nie używa zmiennych globalnych, więc działa stabilnie nawet na 64 wątkach.”

---

## Slajd 8 — Prezentacja aplikacji: interfejs użytkownika (~30 s)
**Na co wskazać:** 3 okna podglądu u góry, potem przyciski, suwaki i wybór wątków na dole.  
**Co mówić:**
> „Tak wygląda główne okno programu. U góry mamy trzy podglądy: obraz z zielonym tłem, nowe tło i gotowy wynik. Na dole użytkownik wczytuje zdjęcia, dobiera dwa suwaki zieleni, przełącza się między C++ a Asemblerem oraz ustawia liczbę wątków — domyślnie program sam wykrywa, ile wątków ma procesor. Na samym dole wyświetla się dokładny czas samego przetwarzania w milisekundach, bez czasu wczytywania pliku z dysku.”

---

## Slajd 9 — Moduł benchmarkowy i weryfikacja zgodności (~25 s)
**Na co wskazać:** tabela wyników i przycisk eksportu do CSV.  
**Co mówić:**
> „W drugiej zakładce zrobiłem automatyczny moduł testowy. Jednym kliknięciem mierzy czas dla 1, 2, 4, 8, 16, 32 i 64 wątków — dla obu bibliotek po kolei. Pierwsze uruchomienie to rozgrzewka, a wynik jest średnią z 5 kolejnych prób. Gotową tabelę można od razu wyeksportować do pliku CSV, a na pierwszej zakładce jednym przyciskiem sprawdzić, czy C++ i Asembler wygenerowały dokładnie ten sam obraz.”

---

## Slajd 10 — Status prac i DEMO NA ŻYWO (~1,5 min)
**Co mówić przed przełączeniem na program:**
> „Wszystkie założenia projektu są już gotowe, więc pokażę krótko, jak aplikacja działa w praktyce.”

**Szybka ścieżka kliknięć (ok. 1,5 min):**
1. Uruchom `bin\x64\Release\GreenScreenApp.exe` z Eksploratora.
2. Kliknij **Wczytaj Greenscreen** → `test_images\M_1920x1080_greenscreen.bmp`.
3. Kliknij **Wczytaj Tło** → `test_images\M_1920x1080_tlo.bmp`.
4. Zaznacz **ASM x64 (AVX2)** → kliknij **Przetwórz** (pokaż wynik i czas ~1 ms).
5. *(Fajny efekt na żywo)* Wskaż ciemnozielone kółko w prawym dolnym rogu: zjedź samym suwakiem **Próg zieleni** poniżej `75` (np. na `60`, przy domyślnej tolerancji `35`) i kliknij **Przetwórz** — kółko zniknie. Cofnij suwak na `100`.
6. Kliknij **Porównaj C++ vs ASM** → pokaż okienko: **ZGODNOŚĆ 100% (0 różnic)**.
7. Przejdź na zakładkę **Benchmark** → kliknij **Uruchom pełny benchmark** (trwa ok. 2–3 sekundy) i pokaż wypełnioną tabelę.
8. Wróć do prezentacji (`Alt+Tab`) na Slajd 11.

---

## Slajd 11 — Zależności czasowe: 1 wątek dla S, M, L (~35 s)
**Na co wskazać:** niebieskie (C++) vs zielone (ASM) słupki i żółte etykiety przyspieszenia.  
**Co mówić:**
> „Przejdźmy do wyników pomiarów dla trzech rozmiarów obrazów: HD, Full HD i 4K.  
> Na tym wykresie widać porównanie na jednym wątku, czyli czysty efekt optymalizacji w Asemblerze. W rozdzielczości HD i Full HD Asembler jest ponad **2,3 razy szybszy** od zoptymalizowanego C++ — w Full HD schodzimy z 2,77 ms do 1,19 ms. W 4K średnia to 1,64 razy szybciej przez jeden chwilowy skok systemu w trakcie testu, a typowy czas to około 4,7 ms wobec ponad 10 ms w C++, czyli też ponad dwukrotne przyspieszenie.”

---

## Slajd 12 — Skalowalność wielowątkowa 1–64 wątki (~35 s)
**Na co wskazać:** spadek między 1 a 4 wątkami oraz płaską linię od 4 do 64 wątków na obu wykresach.  
**Co mówić:**
> „Tutaj widać, jak zmienia się czas przy zwiększaniu liczby wątków od 1 do 64 — po lewej Full HD, po prawej 4K.  
> Między 1 a 4 wątkami czas wyraźnie spada — w Full HD poniżej 1 milisekundy, a w 4K do około 4 milisekund. Powyżej 4 wątków wykresy obu bibliotek praktycznie się spłaszczają, a przy 32 i 64 wątkach zysku już nie ma, czasem widać nawet lekkie spowolnienie. Dlaczego tak się dzieje — wyjaśniam na kolejnym slajdzie.”

---

## Slajd 13 — Zestawienie liczbowe i bariera pamięci RAM (~40 s)
**Na co wskazać:** tabela po lewej (wiersze 4–16 wątków) i niebieski kafelek po prawej.  
**Co mówić:**
> „Ten płaski odcinek wykresu to bardzo ciekawe zjawisko — tzw. bariera pamięci RAM (*Memory Wall*). Nasz algorytm wykonuje mało obliczeń na jeden piksel, ale w 4K musi przesłać przez pamięć prawie 75 megabajtów danych. Czas około 4 milisekund oznacza, że dobijamy do realnej przepustowości pamięci RAM komputera, więc dodawanie kolejnych wątków nie przyspiesza już pracy.  
> W praktyce świetnie widać tu jednak zaletę Asemblera: osiąga on tę maksymalną prędkość już przy **1–2 wątkach**, podczas gdy C++ potrzebuje do tego 4 wątków. Dzięki temu w realnej aplikacji zostaje więcej wolnych rdzeni procesora na inne zadania. Z kolei powyżej 16 wątków — czyli liczby wątków mojego procesora — dochodzi już narzut przełączania zadań przez system.”

---

## Slajd 14 — Podsumowanie i wnioski (~25 s)
**Na co wskazać:** 4 kafelki wniosków.  
**Co mówić:**
> „Podsumowując: aplikacja działa stabilnie, daje w stu procentach identyczne wyniki w C++ i w Asemblerze, a ręczna wektoryzacja AVX2 przyniosła ponad dwukrotne przyspieszenie na jednym wątku. Testy pokazały też bardzo wyraźnie, że przy przetwarzaniu dużych obrazów kluczowa jest nie tylko moc obliczeniowa procesora, ale też przepustowość pamięci RAM.  
> W przyszłości projekt można łatwo rozwinąć o podgląd na żywo z kamery internetowej czy łagodne wygładzanie krawędzi wokół postaci. Dziękuję bardzo za uwagę i zapraszam do pytań.”

---

## Ściągawka awaryjna (TYLKO gdyby prowadzący sam dopytał o szczegóły z kodu ASM)

* **Jakich instrukcji wektorowych użyłeś?**  
  Rejestry 256-bitowe `YMM` (AVX2): ładowanie 2×128 bitów (`vmovdqu` + `vinserti128`), rozdzielenie kanałów B/G/R przez `vpshufb`, odejmowanie z nasyceniem `vpsubusb`, porównania `vpcmpeqb` i mieszanie maską przez `vpblendvb` — bez wolnych `PINSRB`/`PEXTRB`.
* **Jak rozwiązałeś porównanie bajtów bez znaku `0..255`?**  
  Zamiast `vpcmpgtb` (które działa ze znakiem `-128..127`) użyłem odejmowania z saturacją bez znaku `vpsubusb` + sprawdzenia zera przez `vpcmpeqb` — działa bez przepełnień w całym zakresie `0..255`.
* **Czy kod jest bezpieczny pod Windows x64 ABI i dla 64 wątków?**  
  Tak: zachowuję rejestry nieulotne (`RBX, RSI, RDI, R12, R13`, `XMM6–XMM11`) na stosie wyrównanym do 16 bajtów, nie używam zmiennych globalnych, a przed `ret` wywołuję `vzeroupper`.
* **Jak obsługujesz koniec wiersza i padding BMP?**  
  Pętla AVX2 działa dopóki zostało co najmniej 28 bajtów pikseli w wierszu, a ostatnie piksele domyka bezpieczna pętla skalarna — bez wychodzenia poza bufor i bez ruszania bajtów paddingu (`FC /B` = 0 różnic nawet dla `1001×703`).
