// Every plain setting of the panel: pages, search and key binding are all built from this list.
// `path` is the JSON path in radar_settings.json. A row without `kind` is an on/off feature (its path is the
// FeatureToggles id). A feature registered in FeatureToggles.cs but missing here still shows up, under "Novidades".
const num = (min, max, step = 1, unit) => ({ kind: 'num', min, max, step, unit });
const EX = 'ex';

export const PAGES = [
  { id: 'inicio', title: 'Início', icon: 'home', lead: 'A área em que você está e o que está ligado.' },
  {
    id: 'mapa', title: 'Mapa', icon: 'map', group: 1, lead: 'O que o radar desenha por cima do mapa do jogo.', preview: true,
    sections: [
      { title: 'O que aparece', rows: [
        { path: 'showTerrain', name: 'Terreno', help: 'Pinta o chão por onde dá para andar, mesmo onde você ainda não passou.' },
        { path: 'gameIcons', name: 'Ícones do jogo', help: 'Usa os desenhos do próprio Path of Exile 2. Desligado, valem as formas de Ícones e regras.' },
        { path: 'gameIconScale', ...num(0.5, 2.5, 0.05, '×'), name: 'Tamanho dos ícones do jogo' },
        { path: 'showIconLabels', name: 'Nomes ao lado dos ícones', help: 'O texto de cada regra, como Waypoint ou Strongbox.' },
        { path: 'showPlayerBlip', name: 'Minha posição', help: 'O ponto no meio do mapa, onde está o seu personagem.' },
        { path: 'showNavPaths', name: 'Rotas', help: 'A linha até os destinos escolhidos, no mapa e no chão.' },
        { path: 'mapBossLandmarks', name: 'Arena do boss', help: 'Marca a arena assim que o mapa carrega.' },
        { path: 'useCuratedLandmarks', name: 'Nomes fáceis nos pontos', help: 'Usa o nome da comunidade (boss, saída, recompensa) no lugar do código do jogo.' },
        { path: 'styles.landmark.enabled', name: 'Pontos sem regra própria', help: 'Marca também os pontos do mapa que não têm ícone em Ícones e regras.' },
        { path: 'hideJunk', name: 'Esconder enfeites', help: 'Tira do mapa os efeitos visuais que o jogo lista como objeto.' },
      ] },
      { title: 'Cor do terreno', rows: [
        { path: 'terrain.interiorColor', opacity: 'terrain.interiorOpacity', kind: 'tint', name: 'Chão' },
        { path: 'terrain.edgeColor', opacity: 'terrain.edgeOpacity', kind: 'tint', name: 'Paredes', help: 'O contorno das salas e corredores.' },
      ] },
      { title: 'Quando e como desenha', rows: [
        { path: 'alwaysShowOverlay', name: 'Mostrar com o jogo em segundo plano', help: 'Bom para ver o resultado enquanto mexe aqui. O auto-flask continua parado fora do jogo.' },
        { path: 'fpsCap', kind: 'select', cast: Number, name: 'Quadros por segundo', help: 'Menos quadros pesam menos no jogo.',
          options: [[0, 'Igual ao monitor'], [30, '30'], [60, '60'], [90, '90'], [120, '120'], [144, '144'], [165, '165'], [240, '240']] },
        { path: 'landmarkClusterGap', ...num(0, 64, 1, 'blocos'), name: 'Juntar pontos repetidos', help: 'Pontos iguais a essa distância viram um só. Maior deixa menos marcas no mapa.' },
      ] },
      { title: 'Encaixe com o mapa do jogo', help: 'Só mexa se o desenho estiver torto em relação ao mapa.', rows: [
        { path: 'scaleMul', ...num(0.1, 5, 0.01, '×'), name: 'Escala' },
        { path: 'offX', ...num(-2000, 2000, 1, 'px'), name: 'Mover para o lado' },
        { path: 'offY', ...num(-2000, 2000, 1, 'px'), name: 'Mover para cima ou para baixo' },
      ] },
    ],
  },
  {
    id: 'monstros', title: 'Monstros', icon: 'monster', group: 1, lead: 'Quem é marcado no mapa e a barra de vida em cima de cada um.', preview: true,
    sections: [
      { title: 'No mapa', rows: [
        { path: 'showMonsters', name: 'Marcar monstros', help: 'O ícone e a cor de cada um vêm de Ícones e regras.' },
        { path: 'alwaysMarkRareUnique', name: 'Rares e bosses sempre marcados', help: 'Mesmo sem regra que mande desenhar. Uma regra de esconder ainda vence.' },
        { path: 'rememberRareUnique', name: 'Lembrar rares e bosses', help: 'Deixa um contorno apagado no último lugar em que você viu um.' },
      ] },
      { title: 'Barra de vida', custom: 'hpbars', rows: [
        { path: 'hpBars.height', ...num(1, 30, 1, 'px'), name: 'Altura da barra' },
        { path: 'hpBars.offsetY', ...num(-200, 200, 1, 'px'), name: 'Distância do monstro', help: 'Negativo sobe, positivo desce.' },
        { path: 'hpBars.offsetX', ...num(-200, 200, 1, 'px'), name: 'Mover a barra para o lado' },
      ] },
    ],
  },
  { id: 'regras', title: 'Ícones e regras', icon: 'rules', group: 1, lead: 'O ícone de cada coisa no mapa. Vale a primeira regra ligada que combinar, de cima para baixo.',
    tabs: [['regras', 'Regras'], ['escondidos', 'Escondidos']], keywords: 'cor forma tamanho icone esconder strongbox shrine ritual breach essence bau npc' },
  { id: 'pontos', title: 'Nomes dos pontos', icon: 'pin', group: 1, lead: 'O nome que aparece em cada ponto fixo do mapa: boss, saída, recompensa.', keywords: 'landmark importar exportar renomear' },
  {
    id: 'atlas', title: 'Atlas', icon: 'atlas', group: 2, lead: 'O que destacar e para onde traçar rota no Atlas.',
    tabs: [['mapas', 'Mapas'], ['aparencia', 'Aparência'], ['cores', 'Grupos de cor'], ['hideouts', 'Hideouts']],
    keywords: 'citadel torre boss destacar seta rota grupo de cor',
    sections: [
      { tab: 'aparencia', title: 'Rotas', rows: [
        { path: 'atlasShowRoute', name: 'Desenhar rotas', help: 'A rota do F10 e as automáticas.' },
        { path: 'atlasAutoRoute', name: 'Rota automática no Atlas', help: 'Traça sozinho até cada mapa marcado com rota.' },
        { path: 'atlasNavNearestOnly', name: 'Só até o mais perto de cada', help: 'Uma rota para cada mapa marcado, até o que tem menos passos. Desligado, traça até todos.' },
        { path: 'atlasRouteArrowSpacing', ...num(1.5, 18, 0.5, '×'), name: 'Espaço entre as setas da rota' },
      ] },
      { tab: 'aparencia', title: 'O que fica à vista', rows: [
        { path: 'atlasHideCompleted', name: 'Esconder mapas já feitos' },
        { path: 'atlasHideAccessible', name: 'Esconder mapas que já posso abrir' },
        { path: 'atlasShowBiomeBorder', name: 'Borda com a cor do bioma' },
        { path: 'atlasShowContentIcons', name: 'Ícones de conteúdo', help: 'Breach, boss e outros, em cima dos mapas marcados e dos cobertos.' },
        { path: 'atlasContentIconSize', ...num(12, 64, 1, 'px'), name: 'Tamanho dos ícones de conteúdo' },
      ] },
      { tab: 'aparencia', title: 'Mapas cobertos pela névoa', rows: [
        { path: 'atlasShowFogLabels', name: 'Nomes na névoa do Atlas', help: 'Escreve o mapa e o conteúdo antes de a névoa sair.' },
        { path: 'atlasFogLabelRadius', ...num(0, 100, 1, 'passos'), name: 'Até que distância', help: 'Contando dos mapas que você já pode abrir. Em 0, a névoa toda.' },
      ] },
    ],
  },
  {
    id: 'templo', title: 'Templo', icon: 'temple', group: 2, lead: 'Diz onde pôr cada carta quando você abre o Temple Console.', keywords: 'atziri temple console carta sala medalhao architect incursion',
    sections: [
      { title: 'Guia do templo', rows: [
        { path: 'temple.enabled', name: 'Guia do templo', help: 'Numera as casas e as cartas na ordem de colocar.' },
        { path: 'temple.showPanel', name: 'Quadro com o porquê', help: 'Desligado, ficam só os números no tabuleiro.' },
        { path: 'temple.atziri', name: 'Meta: chegar na Atziri', help: 'Desligado, o guia monta o templo que rende mais moeda.' },
        { path: 'temple.fullTree', name: 'Árvore do templo completa', help: 'Ligue se você tem todos os Temple Points do Atlas: as salas vão até o IV.' },
      ] },
    ],
  },
  {
    id: 'expedition', title: 'Expedition', icon: 'expedition', group: 2, lead: 'Planejador da Grand Expedition, monólitos, essences e ilhas.',
    tabs: [['plano', 'Planejador'], ['monolitos', 'Monólitos e essences'], ['ilhas', 'Ilhas']], keywords: 'rumour rumor barco logbook runeshape',
    sections: [
      { tab: 'plano', title: 'Planejador', rows: [
        { path: 'expeditionPlanner.enabled', name: 'Planejar a Grand Expedition', help: 'Diz onde pôr cada explosivo e em que ordem.' },
        { path: 'expeditionPlanner.showPanel', name: 'Quadro com o plano no jogo' },
        { path: 'expeditionPlanner.panelFullList', name: 'Quadro com a lista completa', help: 'Desligado, só os remnants que pedem uma decisão.' },
        { path: 'expeditionPlanner.showOnGround', name: 'Guia no chão', help: 'Com o mapa fechado, mostra a rota e o próximo explosivo.' },
        { path: 'expeditionPlanner.showChests', name: 'Baús por tipo', help: 'Cada tipo de recompensa com a sua cor.' },
        { path: 'expeditionPlanner.freezeRoute', name: 'Travar a rota', help: 'Não muda o plano enquanto você coloca os explosivos.' },
        { path: 'expeditionPlanner.hideAfterDetonation', name: 'Sumir depois da explosão' },
        { path: 'expeditionPlanner.useTerrain', name: 'Respeitar o terreno', help: 'Só sugere lugar onde dá para andar.' },
        { path: 'expeditionPlanner.autoMapMods', name: 'Ler os mods do mapa', help: 'Soma sozinho o alcance e o raio extras do mapa.' },
        { path: 'expeditionPlanner.replan', kind: 'action', label: 'Refazer', name: 'Refazer o plano agora', help: 'Mantém os explosivos que você já colocou.' },
        { path: 'expeditionPlanner.detailHold', kind: 'hold', name: 'Segurar para ver detalhes', help: 'Enquanto a tecla estiver apertada, mostra tudo de cada remnant.' },
      ] },
      { tab: 'plano', title: 'Quanto vale cada baú', help: 'O plano busca a maior soma. Um baú de 10 vale por dez marcadores comuns.', rows: [
        { path: 'expeditionPlanner.weights.currencyRare', ...num(0, 100, 0.5), swatch: '#ffd126', name: 'Currency rara' },
        { path: 'expeditionPlanner.weights.unique', ...num(0, 100, 0.5), swatch: '#ff801a', name: 'Unique' },
        { path: 'expeditionPlanner.weights.runes', ...num(0, 100, 0.5), swatch: '#bf80ff', name: 'Runes' },
        { path: 'expeditionPlanner.weights.maps', ...num(0, 100, 0.5), swatch: '#8cf28c', name: 'Mapas' },
        { path: 'expeditionPlanner.weights.currency', ...num(0, 100, 0.5), swatch: '#f2eba6', name: 'Currency comum' },
        { path: 'expeditionPlanner.weights.generic', ...num(0, 100, 0.5), swatch: '#cccccc', name: 'Outros baús' },
        { path: 'expeditionPlanner.weights.relic', ...num(0, 100, 0.5), name: 'Relic' },
        { path: 'expeditionPlanner.weights.marker', ...num(0, 100, 0.5), name: 'Marcador comum' },
      ] },
      { tab: 'plano', title: 'Remnants e reroll', rows: [
        { path: 'expeditionPlanner.highValueDiv', ...num(0, 1000, 0.1, 'div'), name: 'Remnant prioritário a partir de', help: 'Nunca sai do plano para dar lugar a um mais barato.' },
        { path: 'expeditionPlanner.changeMinGainPct', ...num(0, 1000, 1, '%'), name: 'Avisar para trocar a recompensa', help: 'Quando outra oferta vale pelo menos isso a mais.' },
        { path: 'expeditionPlanner.rerollCostMultiple', ...num(0, 100, 0.5, '×'), name: 'Sugerir reroll abaixo de', help: 'Quantas vezes o preço do Liquid Verisium a melhor recompensa precisa valer.' },
        { path: 'expeditionPlanner.rerollMaxPerMap', ...num(0, 99), name: 'Rerolls por mapa' },
        { path: 'expeditionPlanner.rerollMinHoles', ...num(0, 12), name: 'Reroll só com tantos buracos' },
      ] },
      { tab: 'plano', title: 'Ajuste fino do cálculo', fold: true, help: 'Os valores de fábrica foram medidos no jogo. Mude um por vez.', rows: [
        { path: 'expeditionPlanner.baseRange', ...num(20, 1000), name: 'Alcance entre explosivos' },
        { path: 'expeditionPlanner.baseRadius', ...num(5, 300), name: 'Raio da explosão' },
        { path: 'expeditionPlanner.extraRangePct', ...num(-90, 500, 1, '%'), name: 'Alcance extra', help: 'O que vem do logbook ou do Atlas, fora do mapa.' },
        { path: 'expeditionPlanner.extraRadiusPct', ...num(-90, 500, 1, '%'), name: 'Raio extra' },
        { path: 'expeditionPlanner.defaultExplosives', ...num(0, 100), name: 'Explosivos quando não dá para ler' },
        { path: 'expeditionPlanner.nextCircles', ...num(0, 5), name: 'Próximas explosões desenhadas' },
        { path: 'expeditionPlanner.detailMaxDist', ...num(0, 1000), name: 'Distância para abrir os detalhes' },
        { path: 'expeditionPlanner.remnantWeightPerDiv', ...num(0, 1000, 0.5), name: 'Peso de 1 divine em remnant' },
        { path: 'expeditionPlanner.replanChestMinWeight', ...num(0, 100, 0.5), name: 'Baú novo que muda o plano', help: 'Peso mínimo para refazer a rota travada.' },
        { path: 'expeditionPlanner.tierWeight', ...num(0, 5, 0.01), name: 'Peso do tier da rune' },
        { path: 'expeditionPlanner.overlapPenalty', ...num(0, 20, 0.1), name: 'Desconto por explosões sobrepostas' },
        { path: 'expeditionPlanner.matchTolerance', ...num(5, 200), name: 'Folga para seguir o plano' },
        { path: 'expeditionPlanner.rerollKeepTier', ...num(1, 6), name: 'Tier de rune que evita o reroll', help: '4 é S, 5 é SS.' },
        { path: 'expeditionPlanner.rerollAggressiveCostMultiple', ...num(0, 100, 0.5, '×'), name: 'Reroll em mapa de muitos buracos' },
        { path: 'expeditionPlanner.rerollMaxPerMapAggressive', ...num(0, 99), name: 'Rerolls nesse tipo de mapa' },
        { path: 'expeditionPlanner.fallbackVerisiumEx', ...num(0, 10000, 1, EX), name: 'Liquid Verisium sem preço' },
        { path: 'expeditionPlanner.fallbackExPerDiv', ...num(1, 100000, 1, EX), name: 'Divine sem preço' },
      ] },
      { tab: 'monolitos', title: 'Monólitos', rows: [
        { path: 'monoliths.enabled', name: 'Recompensa dos monólitos', help: 'Mostra o que cada um dá e quanto vale, antes de abrir.' },
        { path: 'monoliths.showMapLabel', name: 'Valor no mapa' },
        { path: 'monoliths.showPanel', name: 'Quadro com a lista no jogo' },
        { path: 'monoliths.panelCollapsed', name: 'Quadro recolhido', help: 'O mesmo que clicar no título dele no jogo.' },
        { path: 'monoliths.hideCollected', name: 'Esconder os já coletados' },
        { path: 'monoliths.tradeGemPrices', name: 'Preço de gem nível 20 pelo trade', help: 'Consulta o site oficial, no máximo uma busca a cada 15 segundos.' },
        { path: 'monoliths.minValueEx', ...num(0, 100000, 1, EX), name: 'Esconder abaixo de', help: 'Vale para o ícone, o quadro e a rota. Em 0, mostra todos.' },
        { path: 'monoliths.highlightMinEx', ...num(0, 100000, 1, EX), name: 'Destacar a partir de' },
        { path: 'monoliths.minRewardEx', ...num(0, 100000, 0.5, EX), name: 'Recompensa mínima na lista' },
      ] },
      { tab: 'monolitos', title: 'Essences', rows: [
        { path: 'essences.enabled', name: 'Cristais de essence no mapa', help: 'Com a lista do que tem dentro e o valor.' },
        { path: 'essences.highlightRare', name: 'Circular o rare preso' },
      ] },
      { tab: 'ilhas', title: 'Ilhas no Atlas', rows: [
        { path: 'atlasShowRumours', name: 'Rumour das ilhas', help: 'Escreve o rumour de cada ilha antes de ela ser revelada.' },
        { path: 'atlasShowBoatLinks', name: 'Ilhas de cada barco', help: 'Linha do barco até as ilhas que ele revela.' },
      ] },
    ],
  },
  {
    id: 'precos', title: 'Preços', icon: 'price', group: 2, lead: 'Quanto vale cada coisa, pelo poe.ninja.',
    sections: [
      { title: 'Geral', custom: 'prices', rows: [
        { path: 'hoverPrice.priceUnit', kind: 'select', name: 'Moeda dos preços', help: 'Vale para todo preço que o radar mostra. No jogo, F11 troca.',
          options: [['Auto', 'Automática'], ['Exalted', 'Exalted'], ['Divine', 'Divine']] },
        { path: 'groundItems.league', kind: 'text', name: 'Liga', help: 'Em branco, usa a liga do seu personagem.' },
        { path: 'groundItems.minQuantity', ...num(0, 1000, 1, 'anúncios'), name: 'Desconfiar com menos de', help: 'Preço com poucos anúncios ganha um “?”. Em 0, nunca avisa.' },
      ] },
      { title: 'Itens no chão', rows: [
        { path: 'groundItems.enabled', name: 'Preço nos itens do chão', help: 'Desligado, some também o preço do Ritual e do Runeforge.' },
        { path: 'groundItems.anchorValuesToTags', name: 'Preço colado na etiqueta do jogo' },
        { path: 'groundItems.uniqueMinEx', ...num(0, 100000, 0.1, EX), name: 'Unique a partir de' },
        { path: 'groundItems.currencyMinEx', ...num(0, 100000, 0.1, EX), name: 'Currency a partir de' },
        { path: 'groundItems.otherMinEx', ...num(0, 100000, 0.1, EX), name: 'O resto a partir de', help: 'Runes, essences, fragments e outros.' },
        { path: 'groundItems.highlightMinEx', ...num(0, 100000, 1, EX), name: 'Destacar a partir de' },
        { path: 'groundItems.categories', kind: 'chips', name: 'Tipos com preço no chão',
          options: [['Uniques', 'Uniques'], ['Currency', 'Currency'], ['Runes', 'Runes'], ['SoulCores', 'Soul Cores'], ['UncutGems', 'Uncut Gems'], ['Essences', 'Essences'], ['Fragments', 'Fragments'],
            ['Tablets', 'Tablets'], ['Delirium', 'Delirium'], ['Idols', 'Idols'], ['Abyss', 'Abyss'], ['Ritual', 'Ritual'], ['Breach', 'Breach'], ['Expedition', 'Expedition']] },
      ] },
      { title: 'Com o mouse no item', rows: [
        { path: 'hoverPrice.enabled', name: 'Preço ao passar o mouse', help: 'No inventário, no stash, no vendor e nas recompensas.' },
        { path: 'hoverPrice.highlightMinEx', ...num(0, 100000, 1, EX), name: 'Destacar o preço do mouse a partir de' },
        { path: 'hoverPrice.suppressOnRitualTiles', name: 'Sem repetir no Ritual', help: 'Esconde o do mouse quando o item já mostra o próprio preço.' },
      ] },
      { title: 'Telas de recompensa', rows: [
        { path: 'groundItems.showRitual', name: 'Preço no Ritual' },
        { path: 'groundItems.showRuneforge', name: 'Preço no Runeforge' },
      ] },
      { title: 'Currency Exchange', rows: [
        { path: 'currencyExchange.enabled', name: 'Quadro com as melhores taxas', help: 'Aparece quando você abre o Currency Exchange.' },
        { path: 'currencyExchange.collapsed', name: 'Quadro de taxas recolhido' },
        { path: 'currencyExchange.maxRows', ...num(1, 64), name: 'Linhas de cada lado' },
      ] },
    ],
  },
  {
    id: 'flask', title: 'Flask', icon: 'flask', group: 3, lead: 'Aperta o flask por você quando a vida ou a mana cai. Só com o jogo na frente.',
    sections: [
      { title: 'Auto-flask', rows: [
        { path: 'autoFlaskEnabled', kind: 'locked', name: 'Auto-flask', help: 'Por segurança, só liga pelo teclado, dentro do jogo: F8 ou a tecla que você puser aqui.' },
      ] },
      { title: 'Flask de vida', rows: [
        { path: 'lifeFlaskMode', kind: 'select', name: 'O que vigiar', options: [['Health', 'Vida'], ['EnergyShield', 'Energy Shield'], ['Either', 'Os dois']] },
        { path: 'lifeThresholdPct', kind: 'pct', name: 'Usar com a vida abaixo de' },
        { path: 'esThresholdPct', kind: 'pct', name: 'Usar com o Energy Shield abaixo de' },
        { path: 'lifeKey', kind: 'char', name: 'Tecla do flask de vida' },
        { path: 'lifeCooldownMs', ...num(0, 60, 0.1, 's'), factor: 1000, name: 'Espera entre dois flasks de vida' },
      ] },
      { title: 'Flask de mana', rows: [
        { path: 'manaThresholdPct', kind: 'pct', name: 'Usar com a mana abaixo de' },
        { path: 'manaKey', kind: 'char', name: 'Tecla do flask de mana' },
        { path: 'manaCooldownMs', ...num(0, 60, 0.1, 's'), factor: 1000, name: 'Espera entre dois flasks de mana' },
      ] },
    ],
  },
  { id: 'teclas', title: 'Teclas', icon: 'keys', group: 3, lead: 'Uma tecla para ligar e desligar cada função dentro do jogo.', keywords: 'atalho hotkey' },
  { id: 'diagnostico', title: 'Diagnóstico', icon: 'diag', group: 3, lead: 'Registre um problema e mande para o Marcos.', keywords: 'log bug erro zip snapshot versao' },
];

/** Shown in the sidebar on every page. */
export const MASTER = { path: 'overlayEnabled', name: 'Overlay no jogo', help: 'Desligado, nada é desenhado por cima do jogo.' };
/** Bars have their own table on the Monstros page. */
export const HP_BARS = [['Normal', 'normal'], ['Magic', 'magic'], ['Rare', 'rare'], ['Unique', 'unique']]
  .map(([r, css]) => ({ rarity: r, css, path: `hpBar${r}`, name: `Barra de vida: ${r}`, width: `hpBars.width${r}`, border: `hpBars.border${r}`, color: `hpBars.borderColor${r}` }));
/** On the home page. */
export const QUICK = ['showTerrain', 'showMonsters', 'showNavPaths', 'mapBossLandmarks', 'groundItems.enabled', 'hoverPrice.enabled',
  'expeditionPlanner.enabled', 'monoliths.enabled', 'atlasAutoRoute', 'atlasShowFogLabels'];

/** Flat index: every row with the page and tab it lives on. */
export const ROWS = [
  ...PAGES.flatMap(p => (p.sections || []).flatMap(s => s.rows.map(r => ({ ...r, page: p.id, tab: s.tab, section: s.title })))),
  ...HP_BARS.map(b => ({ path: b.path, name: b.name, page: 'monstros', section: 'Barra de vida' })),
  { path: 'atlasShowPlayerHideouts', name: 'Marcar hideouts de jogadores', page: 'atlas', tab: 'hideouts', section: 'Hideouts' },
  { ...MASTER, page: 'inicio' },
];
export const rowOf = path => ROWS.find(r => r.path === path);
/** Page that receives a feature the panel doesn't know yet, by its FeatureToggles group. */
export const GROUP_PAGE = { Overlay: 'mapa', Radar: 'mapa', Map: 'mapa', Monsters: 'monstros', Prices: 'precos', Expeditions: 'expedition', Atlas: 'atlas', Hideouts: 'atlas', Temple: 'templo', Input: 'flask' };
