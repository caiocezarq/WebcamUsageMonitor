# Contribuindo com o Webcam Usage Monitor

Obrigado por considerar contribuir com este projeto! Este documento descreve como propor
mudanças, reportar bugs e enviar pull requests.

## Como reportar um bug

Abra uma issue usando o template "Bug report" e inclua:

- Versão do Windows (`winver`) e build (24H2/25H2/outra).
- Passos para reproduzir.
- O que era esperado vs. o que aconteceu.
- Trecho relevante de `logs\yyyy-MM-dd.log` (remova qualquer dado sensível antes de colar).

## Como propor uma funcionalidade

Abra uma issue usando o template "Feature request", explicando o problema que a
funcionalidade resolve (não apenas a solução desejada) — isso ajuda a avaliar alternativas.

## Ambiente de desenvolvimento

- Visual Studio 2022 (17.8+) com a carga de trabalho ".NET Desktop Development".
- .NET 8 SDK.
- Windows 10 SDK 10.0.19041.0 ou superior.

```powershell
git clone https://github.com/caiocezarq/WebcamUsageMonitor.git
cd WebcamUsageMonitor
dotnet restore
dotnet build -c Debug
```

## Padrões de código

- Siga o `.editorconfig` do repositório (aplicado automaticamente pelo Visual Studio/`dotnet
  format`).
- Comentários e documentação em português, consistente com o restante do projeto.
- Toda API do Windows usada via P/Invoke deve ter um comentário citando a referência oficial
  na Microsoft Learn.
- Não introduza dependências de pacotes comerciais.
- Rode `dotnet build -c Release` sem warnings antes de abrir o PR.

## Enviando um Pull Request

1. Crie um fork e uma branch a partir de `main`: `git checkout -b feature/minha-mudanca`.
2. Faça commits pequenos e descritivos.
3. Garanta que o projeto compila (`dotnet build -c Release`) sem erros/warnings novos.
4. Descreva no PR: o que mudou, por quê, e como foi testado manualmente (este projeto não
   possui testes automatizados de UI/registro por depender fortemente de estado do SO).
5. Atualize o `CHANGELOG.md` na seção "Unreleased".

## Código de conduta

Seja respeitoso e construtivo nas discussões. Críticas ao código são bem-vindas; ataques
pessoais não são tolerados.
