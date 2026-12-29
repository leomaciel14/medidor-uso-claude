# Medidor de uso para Claude

Um medidor pequeno que fica sempre visível na tela do Windows e mostra quanto você já usou do seu plano do Claude: a janela de 5 horas e a semana.

![Medidor mostrando o uso de 5 horas e da semana](docs/medidor.png)

*Imagem com números de exemplo.*

> Projeto pessoal, sem vínculo com a Anthropic. "Claude" é marca da Anthropic.

## Baixar

1. Baixe o `Medidor.Claude.zip` na [versão mais recente](../../releases/latest).
2. Extraia para uma pasta sua.
3. Abra o `Medidor Claude.exe`.

Não precisa de administrador nem de instalação. O programa não tem assinatura digital, então o Windows pode mostrar um aviso na primeira vez. Se preferir, confira o código e [compile você mesmo](#compilar).

## O que você precisa ter

- Windows 10 ou 11 (testado no 11).
- O aplicativo do Claude (com a aba Code já aberta ao menos uma vez), o Claude Code ou a extensão do Claude no VS Code.
- Um plano com limite de 5 horas e semanal, como Pro ou Max.

## Como usar

| Ação | Como |
|---|---|
| Mover | Arraste |
| Mudar o tamanho | Rodinha do mouse |
| Mudar a transparência | Ctrl + rodinha |
| Atualizar na hora | Duplo clique |
| Iniciar com o Windows, fechar e outras opções | Botão direito |

Ele atualiza sozinho a cada 3 minutos. A barra fica amarela a partir de 60% e vermelha a partir de 85%.

## Como funciona

O medidor executa `claude -p "/usage"` no Claude já instalado no seu PC e lê a resposta. Essa consulta não gasta o seu limite.

- Ele não lê sua senha nem seu token.
- Ele não envia seus dados de uso para o autor nem para outros serviços. Quem fala com a Anthropic é o próprio Claude Code.
- Uma vez por dia (e ao abrir), ele consulta esta página do GitHub para saber se há versão nova. Ele só avisa: não baixa nem instala nada sozinho.
- Tamanho, posição e transparência ficam em `%LOCALAPPDATA%\MedidorClaude`.
- "Iniciar com o Windows" grava uma entrada só para o seu usuário, e desmarcar a opção apaga essa entrada.

Como ele depende do texto do `/usage`, uma atualização do Claude pode fazer o medidor parar de ler os números até ser corrigido.

## Atualizar

Quando houver versão nova, aparece "nova versão" no canto do medidor. Clique com o botão direito, escolha "Baixar a versão…", feche o medidor e troque o `.exe` antigo pelo novo. Seus ajustes continuam salvos.

## Problemas comuns

| Mensagem | O que fazer |
|---|---|
| Claude Code não encontrado | Abra a aba Code no aplicativo do Claude uma vez, ou instale o Claude Code. Depois dê um duplo clique no medidor. |
| Botão direito: entrar na conta | Escolha "Entrar na conta do Claude…" no botão direito e faça o login no navegador. |
| O Claude não informou o uso | Atualize o Claude. Contas com chave de API não têm esses limites. |
| Desatualizado há X min | A última consulta falhou. Ele tenta de novo sozinho. |

O Claude Code instalado dentro do WSL não é encontrado.

## Compilar

Dê dois cliques em `compilar.cmd`. Ele usa o compilador de C# do .NET Framework 4, que já vem no Windows, e cria o `.exe` e o `.zip` na pasta `dist`.

Para publicar uma versão, aumente `AssemblyVersion` em `src/MedidorClaude.cs`, compile e crie uma Release com a etiqueta no formato `v1.3`, anexando `dist/Medidor.Claude.zip`.

## Autor

Feito por [Leonardo Maciel](https://www.linkedin.com/in/leonardo-boeira-maciel/).

## Licença

[MIT](LICENSE)
