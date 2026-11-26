# RotaVan — app (responsável e motorista)

App Flutter único para os perfis RESPONSAVEL e MOTORISTA. Administração fica no painel Angular.

## Requisitos

- Flutter 3.50 / Dart 3.14 (`flutter --version`).
- API rodando (ver o README da raiz). Em desenvolvimento: `http://localhost:5053`.
- Para Android: Android SDK + JDK 17. Para iOS: macOS com Xcode.

## Configuração (fora do git)

```powershell
Copy-Item config\local.example.json config\local.json
```

`config/local.json`:

| Chave | Uso |
|---|---|
| `API_BASE_URL` | URL da API. Web/desktop: `http://localhost:5053`; emulador Android: `http://10.0.2.2:5053`. |
| `MAPS_API_KEY` | Chave do Google Maps para o **web** (Maps JavaScript API). Vazia = sem mapa (o app mostra coordenadas). |

Chave do Maps nas plataformas nativas (também fora do git):

- Android: `android/local.properties` → `MAPS_API_KEY=...` (Maps SDK for Android).
- iOS: `ios/Flutter/Local.xcconfig` → `MAPS_API_KEY=...` (Maps SDK for iOS).

Restrinja cada chave no Google Cloud (por app/referer) e nunca a coloque no código.

## Rodando

```powershell
flutter pub get
```

```powershell
flutter run -d chrome --web-port 5100 --dart-define-from-file=config/local.json
```

A porta 5100 é a origem liberada no CORS da API em Development (`Cors:OrigensPermitidas`).
Para Android/iOS troque `-d chrome` pelo dispositivo (`flutter devices`).

Contas de teste aprovadas (só desenvolvimento, com a API no ar):

```powershell
..\..\deploy\scripts\dev-contas-app.ps1
```

As credenciais ficam em `src/Api/RotaVan.Api/App_Data/contas-app-dev.txt` (fora do git).

## Testes

```powershell
flutter analyze
```

```powershell
flutter test
```

Cobrem: validações (CPF, celular, senha), fila de GPS offline, renovação única de token em 401 simultâneos,
mapeamento de ProblemDetails, encerramento de rota sem permissão de GPS e telas de login/cadastro.

## Estrutura

```
lib/
  config.dart          API_BASE_URL / MAPS_API_KEY
  core/                cliente HTTP (refresh), API tipada, modelos, sessão, SignalR, formatação
  gps/                 rastreador do motorista e fila offline
  mapa/                Google Maps (com alternativa sem chave)
  ui/                  rotas (go_router) e telas
```

## Limitações conhecidas

- Builds Android/iOS não foram gerados nesta máquina (sem Android SDK/Xcode); verificado no navegador.
- Push (FCM) não integrado no app: depende do projeto Firebase. O registro de dispositivo já existe na API.
- Sem busca de endereço (geocoding): o ponto é marcado no mapa, pela localização atual ou por coordenadas.
- No navegador o GPS do motorista não roda em segundo plano; o uso real é no app nativo.
