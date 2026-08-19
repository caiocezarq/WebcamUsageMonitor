# Changelog

Todas as mudanças notáveis deste projeto são documentadas neste arquivo.

O formato segue [Keep a Changelog](https://keepachangelog.com/pt-BR/1.0.0/) e o projeto
adota [Versionamento Semântico](https://semver.org/lang/pt-BR/).

## [Unreleased]

Nenhuma mudança pendente.

## [1.0.0] - 2026-07-27

### Adicionado

- Monitoramento em tempo real do uso de webcam via
  `HKCU\...\CapabilityAccessManager\ConsentStore\webcam`, sem polling
  (`RegNotifyChangeKeyValue` + `WaitForMultipleObjects`).
- Identificação de processo (nome, caminho, PID quando possível) para aplicativos Win32
  tradicionais que acessam a câmera.
- Ícone de bandeja gerado em tempo de execução (verde = livre, vermelho = em uso,
  cinza = inicializando), sem dependência de arquivos `.ico` externos.
- Notificações Toast nativas do Windows ao iniciar/encerrar uso da câmera.
- Histórico dos últimos 100 eventos, persistido em `history.json`.
- Configuração persistida em `config.json` (notificações, histórico, iniciar minimizado,
  iniciar com o Windows).
- Inicialização automática via `HKCU\...\CurrentVersion\Run`.
- Reforço defensivo contra suspensão/retorno de suspensão e conexão/remoção de dispositivos
  de captura de vídeo (`WM_POWERBROADCAST` / `WM_DEVICECHANGE`).
- Logger simples com rotação diária (`logs\yyyy-MM-dd.log`).
