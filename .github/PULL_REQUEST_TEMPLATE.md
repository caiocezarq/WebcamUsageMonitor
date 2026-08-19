## O que este PR muda

Descreva resumidamente a mudança.

## Por quê

Qual problema isso resolve ou qual funcionalidade isso adiciona.

## Como foi testado

Este projeto depende fortemente de estado do Windows (registro, notificações, bandeja),
então a maioria das validações é manual. Descreva o que você testou:

- [ ] `dotnet build -c Release` sem erros/warnings novos
- [ ] Testado manualmente no Windows 11 (versão/build: ____)
- [ ] Verificado que o ícone muda corretamente ao abrir/fechar Chrome/Teams/etc.
- [ ] Verificado notificações Toast
- [ ] Verificado histórico e configuração persistidos corretamente

## Checklist

- [ ] Atualizei o `CHANGELOG.md`
- [ ] Comentários citam a referência oficial da Microsoft, quando aplicável a novas APIs Win32
- [ ] Não adicionei dependências de pacotes comerciais
