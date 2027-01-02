# Podpisywanie programu

**Wydanie 1.0.0 wychodzi bez podpisu.** To normalny przebieg: niczego nie trzeba ustawiać, a wydanie podaje sumy SHA-256. Windows (SmartScreen) może wtedy ostrzegać przed instalatorem, a zainstalowany program pokazuje nową wersję i otwiera stronę pobierania, zamiast instalować ją sam.

Gdy zdecydujesz się na podpis, workflow wydania jest przygotowany na trzy usługi. Wybierasz jedną.

Stan z 1 stycznia 2027. „Sprawdź” oznacza, że nie znalazłem tego w dokumentacji dostawcy.

| | SignPath Foundation | Certum w chmurze (SimplySign) | Azure Artifact Signing |
|-|-|-|-|
| Dla kogo | projekty open source, po przyjęciu | autorzy programów darmowych lub open source | firmy, m.in. z UE; osoby prywatne tylko z USA i Kanady |
| Wydawca widoczny w Windows | SignPath Foundation | „Open Source Developer” i Twoje dane | nazwa firmy po weryfikacji (sprawdź) |
| Koszt | bezpłatnie | 49 € netto; na jaki okres: sprawdź | od 9,99 USD miesięcznie, 5000 podpisów w cenie |
| Działa w GitHub bez Twojego komputera | tak | nie, potrzebny SimplySign Desktop i kod z telefonu | tak |

**Dla osoby prywatnej z Polski** realne są Certum (od razu) i SignPath (gdy projekt ma już wydanie i użytkowników). Azure tylko na firmę. Czy wystarczy jednoosobowa działalność: sprawdź przed zakupem.

## Zanim zaczniesz

W GitHub: Settings > Environments > `release-signing` (jeśli go nie ma: New environment).

1. Deployment branches: tylko `master`.
2. Required reviewers: Ty. Każde użycie podpisu będzie czekać na Twoją zgodę.
3. Sekrety i zmienne z tabel poniżej wpisuj **w tym środowisku**, nie w całym repozytorium. Pull requesty, także z forków, nie mają do nich dostępu.

Na koniec ustaw zmienną `SIGNING_PROVIDER`. Gdy brakuje któregoś ustawienia, workflow kończy się błędem i nie wypuszcza niepodpisanych plików.

Nigdy nie wpisuj haseł, kodów ani kluczy do plików w repozytorium, zgłoszeń ani czatu.

## SignPath Foundation

Warunki, które trzeba spełnić ([signpath.org/terms](https://signpath.org/terms)):

- Projekt ma już wydanie w takiej postaci, jaka ma być podpisywana. **Pierwsze wydanie musi więc wyjść bez podpisu.**
- Program uruchamiany przez użytkownika musi mieć sprawdzalną reputację. O przyjęciu decyduje SignPath.
- Bez żadnych zamkniętych składników (biblioteki systemowe są dozwolone). Przed wnioskiem przejrzyj `THIRD_PARTY_NOTICES.md`, zwłaszcza składniki Microsoftu.
- **Huherko Remote to zmieniony mRemoteNG.** Zmieniony cudzy projekt wolno podpisać tylko przy dodatkowych warunkach, m.in. gdy oryginał publikuje podpisane wydania, a repozytorium jest widocznym forkiem. Zapytaj o to SignPath przed wnioskiem.
- Uwierzytelnianie dwuskładnikowe u wszystkich w zespole i ręczna zgoda na każde wydanie.
- Strona z zasadami podpisywania, podlinkowana z README i strony pobierania. Szkic: [CODE_SIGNING_POLICY.md](../CODE_SIGNING_POLICY.md).

Kroki:

1. Opublikuj pierwsze wydanie i uzupełnij zasady podpisywania.
2. Złóż wniosek na [signpath.org](https://signpath.org).
3. Po przyjęciu dodaj w SignPath system „GitHub.com”, połącz go z projektem i zainstaluj aplikację SignPath w GitHub, tylko dla tego repozytorium ([opis](https://docs.signpath.io/trusted-build-systems/github)).
4. Ustaw w SignPath konfigurację plików. Dostaje ZIP z plikami `.exe` i `.dll` w podfolderach, a osobno ZIP z plikiem `.msi`. Wszystkie mają produkt „Huherko Remote” i jedną wersję. Dokładny zapis: sprawdź w ich dokumentacji.

| Rodzaj | Nazwa | Wartość |
|-|-|-|
| sekret | `SIGNPATH_API_TOKEN` | token użytkownika z prawem zgłaszania podpisów |
| zmienna | `SIGNPATH_ORGANIZATION_ID` | identyfikator organizacji |
| zmienna | `SIGNPATH_PROJECT_SLUG` | nazwa projektu |
| zmienna | `SIGNPATH_POLICY_SLUG` | nazwa zasad podpisywania |
| zmienna | `SIGNING_PROVIDER` | `signpath` |

Każde wydanie to pięć zgłoszeń do zatwierdzenia w SignPath: cztery paczki programu i instalator. Workflow czeka na każde do 2 godzin.

## Certum Open Source Code Signing w chmurze

1. Kup [Open Source Code Signing on SimplySign](https://shop.certum.eu/open-source-code-signing-on-simplysign.html).
2. Potwierdź tożsamość: automatycznie (kamera i dokument) albo skanem dokumentu. Podaj dane dokładnie jak w dokumencie, także adres ([instrukcja](https://files.certum.eu/documents/manual_en/CS-Open_Source_Code_Signing_in_the_cloud_Certificate_activation.pdf)).
3. Aktywuj certyfikat z kluczem „w chmurze” i uruchom aplikację SimplySign w telefonie.
4. Na komputerze z Windows zainstaluj SimplySign Desktop i Windows SDK (`signtool`). Połącz się nazwą użytkownika i kodem z telefonu. Certyfikat pojawi się w Windows.
5. Skopiuj odcisk certyfikatu (thumbprint, 40 znaków) z jego szczegółów.

Workflow musi podpisywać na tym komputerze, więc na czas wydania staje się on maszyną GitHub Actions (self-hosted runner):

1. Settings > Actions > Runners > New self-hosted runner. Nadaj własną etykietę, np. `huherko-signing`.
2. Uruchom go poleceniem `run.cmd` w tej samej sesji Windows co SimplySign Desktop, a nie jako usługę. Zainstaluj też PowerShell 7.
3. **Po wydaniu usuń go.** Repozytorium jest publiczne, a GitHub odradza wtedy takie maszyny: pull request mógłby uruchomić na nich obcy kod. Przed dodaniem ustaw Settings > Actions > General > wymaganie zgody dla wszystkich zewnętrznych autorów.

| Rodzaj | Nazwa | Wartość |
|-|-|-|
| zmienna | `SIGNING_CERTIFICATE_THUMBPRINT` | odcisk certyfikatu |
| zmienna **repozytorium** | `SIGNING_RUNNER` | etykieta maszyny, np. `huherko-signing` |
| zmienna | `SIGNING_PROVIDER` | `certificate-store` |

Sprawdź: jak długo trwa połączenie SimplySign i czy karta nie pyta o PIN przy każdym pliku. Limit to 5000 podpisów miesięcznie; wydanie zużywa ok. 130. Bez runnera można sprawdzić sam podpis na swoim komputerze: `Tools\Signing.ps1 Sign -Staging <folder> -Thumbprint <odcisk>`.

## Azure Artifact Signing

Dawniej Trusted Signing. Publiczny certyfikat dostają organizacje m.in. z Unii Europejskiej, a osoby prywatne tylko z USA i Kanady ([opis](https://learn.microsoft.com/azure/artifact-signing/quickstart)).

1. Załóż subskrypcję Azure. W niej: Resource providers > `Microsoft.CodeSigning` > Register.
2. Utwórz Artifact Signing Account (plan Basic).
3. Nadaj sobie rolę **Artifact Signing Identity Verifier** i złóż Identity validation: Organization, Public. Trwa od 1 do 30 dni roboczych.
4. Utwórz Certificate profile typu **Public Trust**.
5. W Microsoft Entra zarejestruj aplikację dla GitHub (federated credential, bez hasła): repozytorium `traczpol-ai/Mremote-Huherko`, typ Environment, nazwa `release-signing`. Dokładne pola: sprawdź w [opisie azure/login](https://github.com/Azure/login).
6. Nadaj tej aplikacji rolę **Artifact Signing Certificate Profile Signer**.

| Rodzaj | Nazwa | Wartość |
|-|-|-|
| sekret | `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` | identyfikatory aplikacji, katalogu i subskrypcji |
| zmienna | `AZURE_SIGNING_ENDPOINT` | adres regionu konta |
| zmienna | `AZURE_SIGNING_ACCOUNT` | nazwa konta |
| zmienna | `AZURE_SIGNING_PROFILE` | nazwa profilu certyfikatu |
| zmienna | `SIGNING_PROVIDER` | `azure` |

## Po ustawieniu

1. Uruchom Actions > Release na `master` **bez** zaznaczania „Release build”. Powstanie szkic wydania roboczego.
2. Sprawdź w podsumowaniu „Signed” z właściwym wydawcą, a w pobranym MSI: Właściwości > Podpisy cyfrowe.
3. Usuń szkic. Z opisu wydania i README usuń informację o braku podpisu.

Workflow sam sprawdza, że wrócił dokładnie ten program, który wysłano, że każdy podpis jest ważny i ma znacznik czasu. Cudzych plików (biblioteki, PuTTYNG, .NET) nie podpisuje. Listę ma `Tools/Signing.ps1`.

Nowy certyfikat nie gwarantuje, że SmartScreen od razu przestanie ostrzegać: sprawdź u dostawcy.
