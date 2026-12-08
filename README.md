# Generic Clicker Game

[![Projeto no Itch.io](https://i.postimg.cc/hPsCTZ9m/image.png)](https://eupyetro022.itch.io/generic-clicker-game)
![Versão](https://img.shields.io/badge/version-0.7.1-yellow)
![Downloads](https://img.shields.io/github/downloads/eupyetro0224234/Generic-Clicker-Game/total)
![Licença](https://img.shields.io/badge/license-Proprietária%20Customizada-blue)

**Desative o tradutor do seu navegador ao ler**

> _Esse projeto foi criado para levar um pouco da minha criatividade e vontade de criar algo legal para todos._

---
## Sumário

- [Sobre](#sobre)
- [Funcionalidades](#funcionalidades)
- [Questões Comuns](#questões-comuns)
- [Licença Customizada](#licença-customizada)
- [Contato](#contato)
- [Créditos](#créditos)
- [Changelogs](#changelogs)
---

## Sobre

Este é um jogo clicker feito em Python com Pygame, inspirado em jogos como Cookie Clicker. A ideia é simples: clicar, ganhar pontos e desbloquear upgrades e conquistas.

O projeto foi criado como um experimento pessoal para aprender desenvolvimento de jogos. Apesar do estilo descontraído e meio “meme”, ele foi feito com bastante cuidado (um meme levado a sério).

---

## Funcionalidades

✅ **Clique para ganhar pontos**

✅ **Sistema de upgrades**

✅ **Sistema de conquistas**

✅ **Menus interativos**

✅ **Efeitos visuais de clique**

✅ **Salvamento automático de progresso** 

✅ **Interface responsiva e estilizada**

---

## Licença Customizada

Você tem permissão para usar e modificar este projeto livremente.
No entanto, a publicação de quaisquer versões modificadas ou derivadas do projeto só pode ser feita com fork do projeto ou mediante minha autorização prévia e expressa.
Ou seja, alterações são permitidas para uso pessoal ou interno, mas para distribuir ou publicar essas modificações, você pode fazer um fork ou deve obter minha permissão.

## Mods

Em conjunto com um amigo meu, está sendo desenvolvido um modloader mais fácil e funcional tanto para desenvolvedores tanto para jogadores.

## Questões Comuns

- Esse jogo foi feito com Inteligencia Artificial?

**Sim, os códigos foram revisados e muitos bugs foram corrigidos com auxílio de ia.**

- Por que meu antivírus apita ou bloqueia meu programa mesmo ele sendo seguro?

**Antivírus usam técnicas para identificar comportamentos ou códigos suspeitos, mesmo em programas legítimos. Isso pode causar falsos positivos, quando o antivírus sinaliza algo como vírus sem que haja ameaça real. Isso acontece porque o software pode conter padrões ou operações parecidas com malware, ou por ser um arquivo novo e desconhecido.**

- Quando será lançada a versão 1.0?

**Essa é uma pergunta que eu nem eu sei responder. Só lançarei a versão final quando esse jogo tiver cumprido minhas expectativas.**

- Você pretende ir lançando atualizações frequentes?

**Como uma pessoa só trabalhando, as versões iniciais serão lançadas ao poucos. Então sim, o jogo não acabará na 1.0. Mesmo assim, ferramentas de modding serão disponíveis para a comunidade trabalhar e melhorar o meu jogo**

- Somente o Windows receberá o jogo ou outros sistemas também?

**Por ser complicado ir portando o código conforme eu vou o modificando, por um bom tempo somente o windows terá suporte. Após o lançamento da 0.7 e de ter um sistema agradável pra mods, eu focarei nas outras plataformas, principalmente o android. Usando o [GameHub](https://gamehubemulator.com/), é possível jogar no celular**

- Preciso do .NET instalado?

**Baixando a pasta do jogo nas releases, não. Mas caso você clone o repositório e queira executá-lo no seu PC, sim.**

- Os dados salvos de uma versão funcionam em outra?

**Infelizmente não funcionavam bem da 0.7 para baixo. Pois o arquivo de save era atualizado a cada segundo, seja por novas adições ou por organização. Agora, finalmente ele deu uma estabilizada e problemas como você perder seu save por atualizar, não acontecerão mais**

## Contato
Pyetro — ehopyetro@gmail.com

## Créditos
* [Minecraft Wiki](https://pt.minecraft.wiki/w/Livro_Encantado): Gif do Livro Encantado

## Changelogs
<details> <summary> 0.7.1 - 08/12/26 </summary>

Uma atualização pequena para corrigir o que deixei passar na 0.7 e trazer algumas pequenas adições.

**Configurações**

- Lógica de formatar pontuação recolocada, utilizando uma configuração para alternar agora,

**Conquistas**

- Nova conquista.
- Ao conseguir uma conquista roubando, você tem a possibilidade de torna-la verídica.

**Estatísticas**

- As estatísticas agora vão sendo liberadas aos poucos, conforme você realiza as ações correspondentes.
- Adicionadas novas estatísticas.
- Nova estatística "Versões Jogadas". O save agora registra cada versão em que você abriu o jogo e quando abriu pela primeira vez.
- Timers formatados.

**Eventos**

- Adicionado um som próprio ao receber itens dos eventos.

**Outras mudanças**

- Limpeza de códigos e otimizações gerais.
- Correção de diversos bugs e pequenos ajustes.
- Bug de ao sair e voltar da janela, a tela piscava resolvido.

</details>

<details> <summary> 0.7 - 02/12/26 </summary>

Bom, depois de bastante trabalho, finalmente saiu a v0.7! Essa versão foi praticamente uma reconstrução completa do jogo, com visual renovado, melhorias de desempenho e diversas mudanças nos sistemas já existentes. Por conta dessa reconstrução, infelizmente, os saves das versões anteriores não são compatíveis.

**Tela inicial e apresentação:**

- Jogo totalmente refeito do zero, com visual renovado e melhor desempenho.
- Adicionada uma apresentação animada antes de chegar à tela inicial.
- Nova tela inicial com as opções Jogar, Conquistas, Estatísticas, Inventário, Configurações e Sair.
- Adicionada a tela Sobre, onde é possível consultar a versão atual e o histórico de alterações.
- O atalho Ctrl + L agora retorna para a tela inicial.

**Inventário e eventos:**

- Adicionado o Inventário, onde ficam guardados os itens decorativos conquistados.
- Os itens podem ser virados para consultar suas descrições no verso.
- Os eventos foram reformulados e agora são separados nas abas Ativos, Futuros e Passados.
- Alguns eventos agora podem ser concluídos e, após isso, são movidos para a aba Passados.
- Durante o evento de Natal, a caixa do mini evento vira um presente que pode dar gorros de Natal para o inventário.
- Durante o evento de Ano Novo, o cursor vira um foguete e cada clique no botão solta fogos de artifício.
- Adicionado o evento Troféu da v0.7, que concede um troféu exclusivo ao inventário simplesmente por abrir o jogo enquanto o evento estiver ativo.

**Mini eventos:**

- Adicionada a caixa dourada, um mini evento raro que costuma conceder upgrades grátis e, quando oferece pontos, entrega uma quantidade maior que a caixa comum.

**Trabalhadores e upgrades:**

- Os trabalhadores agora mostram uma barra indicando o tempo de vida restante.
- Os trabalhadores agora entram e saem da tela andando.
- Adicionada uma animação ao liberar o próximo upgrade com o menu aberto: ele aparece inicialmente trancado por um cadeado, que se abre após alguns cliques.

**Estatísticas:**

- As estatísticas foram reorganizadas nas abas Sessão e Ao Todo.
- Adicionadas novas estatísticas, incluindo trabalhadores contratados, comandos utilizados, quantidade de cliques e tempo de sessão.
- Os mini eventos raros agora são contabilizados separadamente, além de aparecerem no total.

**Conquistas e avisos:**

- Adicionadas as conquistas Primeiros de Muitos e duas novas conquistas relacionadas à sorte.
- A lista de conquistas desbloqueadas agora exibe as mais recentes primeiro.
- Os avisos de conquistas, itens recebidos e eventos concluídos agora possuem cores próprias.
- Os avisos podem ser fechados imediatamente utilizando Esc.

**Controles e atalhos:**

- Adicionada uma tela de controles com um teclado desenhado, mostrando todos os atalhos disponíveis.
- Adicionados atalhos com Ctrl para abrir as telas de Conquistas, Eventos, Estatísticas, Sobre, Inventário e Configurações.
- Os menus de upgrades e configurações agora podem ser fixados abertos com Ctrl + U e Ctrl + M.
- Agora é possível visualizar a área de clique do botão segurando F3 e apertando B.

**Console:**

- Adicionados novos comandos, incluindo opções para listar conquistas e upgrades.
- Agora é possível dar, bloquear ou resetar conquistas e upgrades específicos.
- Adicionados comandos para ativar ou desativar o limite e o tempo de vida dos trabalhadores.
- Adicionado comando para restaurar as configurações para o padrão.
- O comando de reset completo agora também restaura as configurações.

**Configurações e interface:**

- Os cliques com o botão direito, botão do meio e a rolagem do mouse agora vêm desativados por padrão.
- A opção de verificar atualizações passou a se chamar Aviso de atualização disponível.
- O painel de ganhos offline não desaparece mais ao abrir os menus de upgrades e configurações.

**Sistema de imagens:**

- As imagens agora também aparecem na tela inicial, junto com a apresentação de abertura.
- Adicionado um botão na tela inicial para visualizar novamente a imagem, disponível após a primeira exibição.
- A opção Exibir imagens só aparece nas configurações depois que a primeira imagem é exibida.

**Outras mudanças:**

- Diversos pequenos ajustes, melhorias e correções.

</details>

<details> <summary> 0.0.06.1 - 27/03/26 </summary>

Como aparentemente virou rotina, toma aqui uma versão .1 a mais kaakak. Essa aqui demorou mais do que deveria pois tive uns problemas com a máquina que eu uso pra desenvolver. Eu infelizmente não consegui recuperar o instalador. Então, pelo menos por enquanto, será apenas o executável (to pensando numa maneira melhor de se intalar o jogo) Além disso, voltei ao PyInstaller para gerar o exe:

- Opções ajustadas para a resolução 100% do Windows (pois aparentemente a grande maioria dos PCs usam ela).

Correções de bugs:

- Corrigido bug em que ao abrir o menu de conquistas ou eventos com os controles sendo exibidos, ele era fechado.
- Corrigido bug em que ao reiniciar o jogo ou ao comprar o upgrade de auto compra do trabalhador, ele simplesmente não comprava.

Trabalhadores:

- Trabalhadores agora têm maior chance de dar mais pontos.
- O auto compra dos trabalhadores agora compra um novo a cada 5 segundos (aperte P para ativar ou desativar a auto compra).
- A mensagem no menu de sair avisando que os trabalhadores ativos seriam perdidos agora só aparece caso realmente existam trabalhadores ativos.

Menus e interface:

- Re-design e padronização do menu de eventos (amém), configurações e estatísticas,
- Todos os menus agora podem ser fechados com Alt + F4.
- Ao apertar C, os controles podem ser mostrados ou ocultos.
- Formatação dos números adicionada (para voltar a padrão, basta clicar em cima da pontuação).
- Ajustes no design do sistema de exibir imagens.
- Adicionada nova opção nas configurações.

Console:

- Novos comandos e ajustes no console.

Sistema de upgrades e conquistas:

- Sistema onde é necessário comprar certa quantidade de upgrades para liberar o próximo.
- Ao segurar, é possível comprar vários upgrades.
- Novos upgrades e novas conquistas adicionados.
- A conquista do console não é mais obrigatória pra se zerar.

Otimizações:
- Otimização no menu, trabalhadores, sistema de conquistas e upgrades.
- Os dados agora só são salvos ao fechar o jogo (por motivos de otimização, então tome cuidado).

Arquivos do jogo:
- Assets do jogo e senhas agora não são mais editáveis (compactados junto com o código).

Outras mudanças:
- A página que abre ao clicar no aviso de atualização agora é a do itch.io, e não mais a do GitHub.
- Diversos pequenos ajustes,
- Você pode ter quanto tempo offline quiser,
- Pela última vez (eu prometo), arquivo que controla o save atualizado para um padrão eterno agora, com uma nova key.


</details>

<details> <summary> 0.0.06 - 04/01/26 </summary>

Como prometido, um bom tempo sem atualizações. Essa atualização ficou pronta a tipo, uma ou duas semanas atrás. Só esperei mais um pouco e adicionei umas coisas que viriam na 0.0.06.1 (ou 07) pois hoje fazem 6 meses desde que começei o projeto e lancei a primeira release. Além disso, é a primeira release de 2026. Feliz ano novo!



- Cronometro de tempo de jogo,
- Reset via R removido, agora somente via console ou apagando o arquivo de save,
- No console, agora pode se usar reset achievements points invés de usar um de cada vez,
- Textos dos upgrades corrigidos,
- Agora, no menu de configurações, é possível controlar o volume dos 2 áudios atuais do jogo, além disso, é possível diminuir o brilho de fundo pra até -35%,
- Conquista nova: Tudo em um,
- Agora não da mais que o app não responde ao carregar o jogo,
- Estatísticas agora são visíveis,
- Sequência,
- Upgrades novos e ajuste nos preços e nomes,
- Quando há algum problema com save, invés de mostrar uma mensagem que no fim ia começar o save do 0, já deixei pra começar direto (por isso, não mexa nos arquivos de save),
- Data para desbloqueio das conquistas;
- Os upgrades agora sobem de preço quando comprados,
- Reformulação visual da tela de escolher os mods (isso foi adiantado pra próxima versão),
- Textos no console resumidos/retirados,
- Agora é possível ganhar pontos enquanto o jogo está fechado,
- Botão de fechar menus do Dragon Mania,
- Bug que ao abrir o menu de configurações com os controles sendo exibidos, ele o fechava corrigido,
- Efeito "glassmorphism" para as opções do menu, pros upgrades, pros controles e para o aviso de conquista concluida.

</details>

<details>  <summary> 0.0.05.2 - 25/10/25 </summary>

Quem diria eu que na minha cabeça ia sumir vindo aqui fazer patches pra coisas mínimas que passaram desapercebidas sksk

- Mini eventos estavam muitos ops, pois eu tinha aumentado usado para testes,
- O upgrade de segurar pra ganhar pontos agora funciona só no botão de subir pontos,
- Nos menus de configurações e eventos, não aparece mais o menu de sair ao dar alt f4.

</details>

 <details> <summary>0.0.05.1 - 24/10/25</summary>

Essa aqui demorou, mas foi por um bom motivo. DEZENAS de bugs que eu só consegui ajustar lendo calmamente cada parte do código estão resolvidos e com algumas mudanças. Além disso, eu só manti como 0.0.05.1 pois agora, para mim, uma atualização de verdade tem que ter pelo menos 5 adições. Não conta remover 1 texto, por exemplo, tem que ser coisas decentes de verdade. Decidi também fazer uma atualização que geralmente serve pra correção de bugs ser uma grande atualização.

- A partir de agora, os assets utilizados pelo jogo não precisam mais ser baixados via internet, eles já vem junto com o executável;
- Jogo agora em tela cheia;
- Ajuste nas posições e tamanhos dos elementos em geral;
- Alguns opções inúteis removidas do menu de configurações;
- Novo design pro menu de conquistas;
- Dezenas de micro adições/mudanças que se eu mencionasse aqui, essa lista estaria maior do que está;
- Agora há um limite de 10 trabalhadores, além de um nerf, pois estavam muito roubados;
- Novos comandos e ajustes pro console;
- Alguns atalhos como U para listar os upgrades e M para abrir as opções do menu;
- Novo upgrade: Trabalhador - Mini Eventos. Ele apenas faz com que se o trabalhador passar pelo mini evento, ele é clicado;
- Áudio para o mini evento: Da ost de Doors;
- Mais um tipo de mini evento.

Foi isso, espero que tenham gostado. Tchau! Eu estou sem saber o que adicionar, então, por mais um tempo, não terão atualizações a n~ão ser que sejam pra mellhorar o desempenho. Até breve.

</details>

<details>
  <summary>0.0.05 - 01/08/25</summary>

Mais uma atualização minúscula pra coleção.

- Nova conquista: Tríplice Coroa,
- Botões para sair dos menus que usam a tela toda sem precisar apertar o esc,
- Ao clicar encima do aviso de atualização disponível, o link das releases é aberto no seu navegador,
- Opção de ativar texturas removida,
- Agora o trabalhador fica embaixo dos elementos, evitando não poder clicar na posição que ele está,
- Eventos adicionados,
- Imagens poderão ser exibidas no código agora.
</details>

<details>
  <summary>0.0.04 - 18/07/25</summary>

Essa é uma grande atualização (provavelmente não a maior em adições pro jogo, mas a maior em mecanicas e personalização)

- Nome alterado para **Generic Clicker Game** (ou abreviado para GCM),
- Primeiro suporte para mods adicionado: Mudar o fundo,
- Confirmação de reset ao apertar o R,
- Agora a quantidade de clicks dados no mini evento são salvos,
- Tela para escolher o mod que queira usar, caso tenha mais de um,
- Correção do bug nas conquistas dos mini eventos (antes ao reiniciar o jogo, ele resetava a quantidade de mini eventos clicados),
- Novo upgrade: Segurar com o botão esquerdo sobe 2 pontos por segundo,
- Novas conquistas: Antes da automação, vem a fase manual e Perfeição 1.5
- Novas configuraçãos: Pular loading e Menu vertical,
- Sistema de carregar dados de uma versão para a outra (funcionando somente a partir dessa),
- Clicar em qualquer lugar da tela com o menu de upgrades aberto o fecha agora,
- Otimização de código: Como o jogo não abre o terminal, todos os prints() sem importância foram removidos,
- Trabalhador temporário, que te da até 5000 pontos.

</details>

<details>
  <summary>0.0.03.1 - 11/07/25</summary>

Igualmente a 0.0.02.1, essa atualização serviu apenas para correções.

- Bug ao clicar em qualquer lugar da tela enquanto o evento está ativo considera como click no evento corrigido,
- Bug do ícone não exibir na barra de tarefas corrigido (a partir da segunda vez que abrir o jogo, o ícone aparecerá normalmente).

</details>

<details>
  <summary>0.0.03 - 11/07/25</summary>

Essa foi uma pequena atualização, o foco dela foi correção de bugs.
  
- Novas conquistas,
- Aviso sonoro de conquistas concluídas,
- Alterações visuais no menu de configurações e controles,
- Mini evento adicionado,
- Ícone novo,
- Novos comandos para o console,
- Configurações novas: Manter o console aberto e Mostrar conquistas ocultas,
- Correção de diversos bugs,
- O precisa apertar enter para abrir agora.

</details>

<details>
  <summary>0.0.02.1 - 07/07/25</summary>
  
- Aviso de update disponível adicionado.

Funcionando apenas dessa versão pra mais recentes. Pras anteriores, infelizmente não funciona.

</details>

<details>
  <summary>0.0.02 - 07/07/25</summary>
  
Ajustes e otimizações de código, reduzindo por volta de 4mb do tamanho do arquivo.

- Sistema para baixar arquivos novo,
- Menu de upgrades,
- Comandos e console,
- Novo menu para conquistas,
- Novos menus: Conquistas e Sair,
- Fade Off ao clicar para sair,
- Confirmação de saída.

</details>

<details>
  <summary>0.0.01 - 04/07/25</summary>
  
Lançamento inicial.

</details>