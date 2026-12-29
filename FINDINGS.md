# Achados

Notas internas, em português. O ambiente, o carregamento de mods e o código protegido do jogo estão descritos no FINDINGS do UI Themes (`xupisco/dw2-uithemes`). Aqui fica só o que é do Overview. Levantado em 2026-11-26 por descompilação (só nomes e assinaturas; os corpos são protegidos) e por testes no jogo.

## API externa

- O jogo não tem nenhuma: nada de HTTP, sockets, pipes ou linguagem de script nos assemblies, e os saves são binários.
- O jogo traz o .NET 8 junto (`includedFrameworks` no `runtimeconfig`), com `System.Net.HttpListener.dll` e `System.Text.Json.dll` na pasta. O servidor do mod usa só isso.
- `HttpListener` em `http://localhost:<porta>/` funciona sem administrador. **confirmado**

## Dados

| O quê | Onde | Estado |
|---|---|---|
| Império do jogador | `ScaledRenderer.PlayerEmpire` (`DWGame.Renderer`) | confirmado |
| Galáxia | `DWGame.Galaxy`; `Galaxy.Ships`, `Galaxy.Orbs`, `Galaxy.Designs` (`GetById`), `Galaxy.Systems` (`TryGetValue`) | confirmado |
| Data | `Galaxy.StarDate`; texto com `TextHelper.ResolveStarDateDescription(starDate)` (ex.: `2757.05.11`) | confirmado |
| Unidades da data | `Constants.YearDateUnits` = 600.000 por ano (o ano é `StarDate / 600000`: 1659345894 = 2765.07), `Constants.YearRealSeconds` = 600 (10 min reais por ano na velocidade 1), `Constants.StartStarDate` = 1652400000 (2754.0) | lido por reflexão (2026-11-27); o ano confere com o texto do jogo |
| Identidade da partida | `Galaxy.RandomSeed` (int), junto com o `EmpireId` do jogador: nome do arquivo de histórico | a conferir se duas partidas podem ter a mesma semente |
| Estaleiros em naves e bases | `Ship.ConstructionSystem` | confirmado |
| Estaleiros em colônias | `Orb.Colony.ConstructionSystem` (o `Orb` não tem campo próprio) | lido, sem item visto ainda |
| Conteúdo do estaleiro | `ConstructionSystem.Yards` (`ConstructionYard.ShipUnderConstructionId`, `DesignId`, `ConstructionType`) e `WaitQueue` (`ConstructionYardWait`, mesmos campos) | confirmado. Item na fila já é uma `Ship` com nome, em 0% (2026-11-26) |
| Estaleiro parado | `ShipUnderConstructionId == 0` e `ConstructionType == Undefined`. O `IsEmpty` disse `false` nesses casos, então não serve | confirmado |
| Nave em construção | já é uma `Ship` (`Galaxy.Ships.GetById`), com `ConstructionLevel` de 0 a 1 subindo ao vivo | confirmado |
| Base feita por nave de construção | fica no estaleiro da própria nave de construção | confirmado |
| Instalações planetárias | `Empire.Colonies` → `Orb.Facilities` → `PlanetaryFacility.ConstructionProgress` | lido, nenhuma em construção vista |
| Pesquisa | `Empire.Research` (`ResearchSystem`): `ResearchQueue` (a fila do jogador), `LatestProjects` (pesquisadas, inclusive as iniciais, com `ProgressRatio` 0 nessas), `NextProjects` (disponíveis fora da fila; o Leandro não as enfileirou). `ResearchProject.ProgressRatio` 0 a 1, `Definition.Name`, `Definition.Size`, `Speed`; `Empire.ConcurrentResearchProjects` = 1 no início | confirmado (2026-11-26) |
| Colônias | `Colony`: `Population.TotalAmount`, `MaximumPopulation`, `DevelopmentLevel`, `TaxRate`, `Corruption`, `EmpireApprovalRating`, `RacialHappiness`, `Unrest`, `IsRebelling`, `Automate*`; `CalculateAnnualRevenue(orb, empire, corruption, true)`; `Orb.Quality`. Goma no início: pop 2,3 bi / máx 5,67 bi, development 0,576, approval 6,76, corruption 0,249, tax 0,16, revenue 31.743, quality 0,82. No painel da colônia: 57% (development), 25% (corruption), "33K @ 16%", aprovação 7, 2301M, Quality 82%, +4,4% (crescimento) | confirmado (2026-11-26): development, corruption, tax e quality vão de 0 a 1; approval é o número cru arredondado. A receita com `includeSupportCosts: true` deu 31.744, exatamente 1.000 a menos que o "Private Colony Revenue, Projected" (32.744) do painel do império; sem os custos de suporte deu 32.744 e bate (`includeSupportCosts: false`). `CalculateGrowthRate(orb, empire)` deu 0,7287, que não corresponde ao +4,4% do painel: fica na API, fora da página |
| Economia | `Empire.Economy.Money` (caixa), `PrivateMoney`, `Empire.MoneyAvailable`, `WarWeariness`; fluxo de caixa = `CalculateCashflowActual(1, true)` (423,9 contra "+424" no painel; o `CalculateCashflowState` deu -1.884) | confirmado (2026-11-26): caixa 9.320, privado 168.348 |
| Império | `Policy`, `GovernmentId`, `ResourcesKnown`, `CriticalMissingResources`, `ResourceShortages`, listas por tipo de nave | só nomes |

## Comandos

| O quê | Como | Estado |
|---|---|---|
| Selecionar e centralizar | `ScaledRenderer.SetSelectedObject(obj)` + `MoveViewNoZoom(obj)`, na thread do jogo | funciona (salto brusco), usado até a 0.12.0 |
| Alternativas com animação | `ScaledRenderer.ZoomToItem(item, gameTime, timePassed, timeInSeconds)`, `ZoomToItemButtonClick(sender, args)` | `ZoomToItem` é o do atalho "aproximar do selecionado" (`UI_ZoomItem`): distância pelo tamanho do objeto (100 + 4 × raio), enquanto o `MoveViewNoZoom` mantém o zoom e pode parar dentro de um planeta. Usado na página e na palette do jogo; conferido no jogo em 2026-12-29 |
| Também existem | `UserInterfaceController.MoveViewToItemHandler`, `SetSelectedObjectHandler` (delegates estáticos) | não testado |

## Janela dentro do jogo (caminho não escolhido)

`UserInterfaceController.AddCustomControl(DWControl)` / `RemoveCustomControl` são públicos. Peças: `DWPanel`, `Dialog`, `ScrollableList`, `DWTextBox`, `DWButton`, `PopupList`. As listas das seções saem de `SubSection.ResolveListItems(DrawDetailType, …)`, e `Ship` e `PlanetaryFacility` implementam `IListDrawable`.

## Teclado

Os atalhos do jogo ignoram modificadores (Ctrl+Alt+letra também dispara a letra).

## Atalhos do jogo como comandos

- `DWGame.DWSettings.KeyMappings` (`KeyMapping`: `Key`, `KeyName`, `ShiftActive`, `UiSection`, `TaskType`, `QueueBaseRole`, `CockpitTaskType`, `Description`) traz os atalhos com os remapeamentos do jogador. `Description` veio vazio em todos.
- `DWGame.InputSystem.HandleKeyPress(galaxy, mapping, gameTime, dt, total, dt)` executa um atalho como se a tecla fosse apertada; roda no postfix de `DWGame.Update(GameTime gameTime)`. **confirmado** (2026-11-26): pausa, telas (Research, Colonies) e ações sem tecla atribuída.
- `DWGame.GetGamePaused()` e `GetGameSpeed()` dão o estado do relógio; `PauseGame`, `ResumeGame`, `ChangeGameSpeed` existem, não usados.

## Recursos

Conferido contra as telas do jogo em 2026-11-26 (painel do império > Resources, e "Resources & Stock Levels").

| O quê | Onde | Estado |
|---|---|---|
| Estoque ("On Hand") | `Empire.CalculateTotalCargoLevels(empireId)` | confirmado (Caslon 4.627, Carbonite 1.104, Cuprica 4.171) |
| Nível a manter ("Maintain") | `Empire.CalculateTotalStockLevels(false)` | confirmado (Caslon 20.000, Carbonite 528, Emeros 100) |
| Taxa por segundo da tela | `ResourceRatesCurrent - ResourceRatesRequired` | confirmado (Caslon 0 - 16,67 = -16,67/s) |
| Preços ("Buy", "Sell") | `ResourcePricesBuy`, `ResourcePricesSell` | confirmado |
| Categorias | as marcas `Resource.IsFuel`, `IsConstruction`, `IsLuxury`. A linha Construction da tabela do jogo tem **todos** os 16 recursos de construção, mesmo os que o império não tem (Dyrillium Quartz e Hexodorium, críticos por estoque zero); Luxury só os que têm demanda ou estoque; Fuel o Caslon. As listas do império (`DetermineConstructionResourcesByTech`, só os da tecnologia atual, 7) não são a regra | confirmado (2026-11-26, listas candidatas no log) |
| Tabela Supply (Adequate / Low / Critical) | crítico = estoque zero (recurso de construção ou combustível, ou com demanda), ou estoque abaixo de metade do Maintain; baixo = abaixo do Maintain | bate com o jogo (Fuel 0/0/1, Construction 14/0/2, Luxury 3/0/2); o limite de "metade" é palpite, não houve "Low" para conferir |
| Não servem | `ResourceRateRequirementsMet` (false para tudo), `CriticalMissingResources` (vazia) | confirmado |
| "Sources" do jogo | conta algo além dos depósitos conhecidos (Emeros "0 of 1" sem depósito conhecido); a nossa coluna se chama Deposits | a investigar |
| Depósitos | `Empire.ExplorationMap.GetAllKnownOrbs(galaxy, empire, 1)`; `Orb.Resources` (`OrbResource.ResourceId`, `Abundance` em %, `DiscoveryLevel` comparado a `ExplorationMap.CheckExplorationLevel(orb)`); estação de mineração = base própria com role de mineração e `Ship.Parent` no orbe | 15 depósitos no save de teste |
| Estação de mineração em obra | já existe como base própria (com role de mineração) desde o início da obra; `Ship.ConstructionLevel` < 1 até ficar pronta. Antes disso o depósito não conta como minerado | visto em 2026-11-26 (Kintaris 10, "building Mining Station here") |

## Sugestões do conselheiro

| O quê | Como | Estado |
|---|---|---|
| Onde ficam | `Empire.EvaluationQueue` (com `IsAdvisorSuggestion`), não em `Empire.Messages`. Toda mensagem passa por essa fila por alguns segundos antes de ir para o log, por isso só as do conselheiro contam | confirmado |
| Na tela | quando o jogo mostra a sugestão no diálogo, ela sai da fila; `UserInterfaceController.EmpireMessageDialogGetActiveMessage()` devolve a que está na tela | confirmado (oferta de contrato) |
| Ação | `GameTask` da mensagem (`Text`: "Build MS-1 (Large Mining Station) at Kintaris 4"); `RelatedObject` vem vazio | confirmado |
| Responder | `ScaledRenderer.OpenMessage(msg, true, false)`, depois o botão do próprio diálogo: `UserInterfaceController.EmpireMessageDialog.YesButton` ("Assign Mission") ou `NoButton` ("Decline"), chamando `PreClickEvent` e `ClickEvent` com `new DWEventArgs(button.ExtraClickData)` (o `ExtraClickData` é a própria `EmpireMessage`) | confirmado (2026-11-26): Accept atribuiu a missão de construção à Shining Lady |
| Alvo da missão de construir | a missão aparece como Build sem alvo na nossa aba Ships (o alvo não é um objeto que resolvemos) | a melhorar |

## Filtro de mensagens do jogo

- O painel em cima da lista de mensagens do jogo ("All Messages 61/69", "Preset: Default") é o `DWRendererBase.MessageFilterPanel` (estático). Cada categoria (abas do painel: `EmpireMessageCategory` Undefined = All, General, Combat, GalaxyNews, AdvisorSuggestions) guarda os subtipos a mostrar em `GameSettings.MessageFiltersAll`, `MessageFiltersGeneral`... (`EmpireMessageSubType`, 70 tipos). O teste do jogo é `EmpireMessage.CheckMessagePassesFilters(galaxy, empire, settings, category, message)` (estático). Visto por reflexão em 2026-11-30.
- Presets do dropdown (print do Leandro, 2026-11-30): All Types, Default, Focussed, Priority. O conteúdo de cada um fica no código da interface (sem corpo nas DLLs); o handler é `MessageFilterPanel.Preset_IndexSelected(int)` (privado, chamado por reflexão em `/api/msgpreset`). O texto do botão (`Presets.Text`) diz o preset atual.
- **Conferido no jogo (2026-11-30):** a categoria Undefined segue o preset da lista "All Messages": com Priority, 15 subtipos e 58 de 529 mensagens; com Default, 61 subtipos e 254 de 531. O "61/69" do painel é a contagem de subtipos ligados (Default 61, All Types 69), não de mensagens. A troca de preset pela página funciona: `Preset_IndexSelected` grava no `GameSettings` (61 → 69 → 61 no log), e o painel do jogo acompanha (testado pelo Leandro).

## Som

- DWGame.DWSettings.MusicVolume (0..1) é o volume da música das opções do jogo; SoundEffectsVolume, UserInterfaceSoundEffectsVolume, NebulaStormSoundEffectsVolume ao lado. DWGame.MusicSystem.Volume existe. A testar (2026-11-26): se mudar MusicVolume em jogo vale na hora (o log do mod mostra o MusicSystem.Volume depois da mudança).
- Mute geral pelas sessões de áudio do processo no Windows (mesmo código do Window Fit); o Windows lembra o mute de um app entre execuções, por isso o mod desfaz o mute ao fechar o jogo.
- O jogo (NAudio) e outros mods declaram a própria classe `MMDeviceEnumerator`; se um deles cria o enumerador antes, `new MMDeviceEnumerator()` falha com "Unable to cast object of type 'MMDeviceEnumerator' to type 'MMDeviceEnumerator'" (visto no UI Themes em 2026-11-29). O mod cria pelo CLSID (`Activator.CreateInstance(Type.GetTypeFromCLSID(...))`) e converte só para a interface.

## Pesquisa

- Abrir a tela de pesquisa num projeto: o atalho do jogo com `UiSection` de pesquisa (mapping 90 no teste) abre a tela; no quadro seguinte, `UserInterfaceController.ResearchScreen` (`ResearchTree`) existe e está visível. `CalculateProjectPosition(project)` dá a posição já descontada do `ScrollOffset` (Armor Plating: 106,2800 com scroll 13,239; 120,3040 com scroll 0); setar `ScrollOffset` rola a árvore e `HoveredProject` destaca. **Confirmado** pelo Leandro em 2026-11-26 (`certinho`). `DisplayRectangle` veio 132x132 (não é o tamanho da tela), então a centralização é aproximada.
- Ids de projeto começam em 0 (Early Beam Weapons tem id 0): 0 é um projeto, não `nenhum`.

## Missões das naves

- `TextHelper.ResolveMissionDescription(galaxy, empire, ship, mission)` dá o texto da missão como no painel do jogo ("Build MS-3 (Large Mining Station) at Kintaris 2", "Mine Kintaris 2, offload at Goma Spaceport", "Survey Osnoa (Alurthas system) (86 secs)"; às vezes sem o espaço antes do tempo). `ShipMission.GetCurrentTarget(galaxy)` é o destino atual.
- Missão `Build`: `PrimaryTarget` é de onde vem o material (Goma) e `SecondaryTarget` é onde a base será construída (Kintaris 2); `BuildDesignId` é o design. **Confirmado** no log em 2026-11-26 (Lone Rebel, Shining Lady). Enquanto a nave vai buscar o material, o estaleiro dela fica vazio: não é estaleiro parado.
- Naves mineradoras mineram sem estação (missão `Mine`/`MineLoad`: "Mine Osnoa (Alurthas system), offload at Goma Spaceport"). O lugar continua em New Mining Locations do jogo, porque essa lista é de lugares sem estação. Em 2026-11-26 a Charming Quest minerava Attarion Fur em Osnoa, e a página dizia "Not mined": agora os depósitos trazem as naves que mineram ali (`ships`, pelo `PrimaryTarget` da missão, que se supõe ser o lugar minerado; o log "Mining ships at work" confere). Que recurso a nave tira: o que ela já carrega daquele lugar; sem carga ainda, qualquer um dos de lá.

## Naves e bases abandonadas

- A aba Exploration → Abandoned Ships and Bases do jogo é `Empire.AbandonedShips` (`PrioritizedTargetList`, na prioridade do jogo: `StellarObject` é a nave, `Available`). `Empire.QueuedAbandonedTargets` são as já ordenadas; `Ship.CanAcquireAbandoned(empire)` diz se dá para tomar.
- Tooltips do jogo (2026-11-26): "Health 59%" (deve ser 1 − `HullDamageLevel`, conferir no log); o raio vermelho é "Our last sighting of this location showed dangerous threats that must first be cleared before civilian ships will travel here" (`Empire.DangerousLocations`, por `LocationId`; o mod testa o `LocationId` da nave e o id do sistema, conferir); o botão à direita é "Repair and Investigate <nave> (Destroyer)", desabilitado com "Construction Ship already repairing (Lucky Beggar)" ou "Ship or base does not need repair".
- **Em aberto:** como se toma uma abandonada com 100% de vida (o botão do jogo fica desabilitado). O log "Abandoned ships" lista as nossas naves cuja missão mira cada uma.

## Novas colônias

- A tela Colonies → New Colonies do jogo é `Empire.ColonizationTargets` (`PrioritizedTargetList`, na prioridade do jogo, como `MiningTargets`); `Empire.QueuedColonizationTargets` são as já pedidas (o botão da bandeira chama `ExecuteTaskQueueColonize(orb, localDeConstrução)`). Visto por reflexão em 2026-11-30, ainda não testado no jogo.
- Adequação (Galactopedia, "Colonization"): qualidade do planeta − mínimo da raça para o tipo + bônus da raça para o tipo; o jogo recomenda 20 ou mais. O mod usa `Empire.DetermineMostSuitableRaceForColony(orb, 0, out best)` para a melhor raça e, por raça do império (`GetColonyRaces`), `Colony.GetSuitabilityAboveColonization(orb, empire, false, race)` chamado numa colônia nossa (método de instância, mas recebe o planeta e o império), com `Race.GetSuitabilityAboveColonization(typeId, quality)` como alternativa. `Empire.CanEmpireColonize(orb, out race, out value, out explanation)` dá o motivo quando não dá.
- Colônia independente: a "chance of successfully colonizing" (o "0% Success" da lista) deve ser `Colony.CalculateIndependentColonizationSuccess(galaxy, empire)`.
- **Conferido no jogo (2026-11-30, log "New colonies"):** a adequação vem como fração (Aspaimawe 0,13 = "+13" na tela). `DetermineMostSuitableRaceForColony`, a conta por colônia e a da raça dão o mesmo número. O "(Low)" é a faixa de adequação: `CanEmpireColonize` volta true com a explicação "LOW SUITABILITY: 13", e o mod tira "Low" dali (`rating`). As estrelas são a própria adequação desenhada, 10 pontos por estrela, com preenchimento parcial (Aspaimawe +13 = uma estrela e um terço). O tooltip do jogo nelas só repete "Human +13" e avisa que abaixo de 20 a colônia tem custo de manutenção alto (print do Leandro, 2026-11-30). `PriorityFactor` e `SortValue` não aparecem na tela.

## Marcas nos ícones de recurso dos lugares

- No diálogo de sugestão do advisor (e nos ícones de recurso dos lugares), o pontilhado é a produção, não o estoque: vermelho "PRODUCTION SHORTAGE x/sec" quando `CalculateResourceRateSurplus(id, false)` < 0, amarelo "PRODUCTION OVERSUPPLY x/sec" quando > 0. **Confirmado** em 2026-11-26 no AS693: Mebnar −0,3066 (0.31/sec), Cuprica −0,5074 (vermelho), Steel +4,5334 (4.53/sec, amarelo).
- A abundância no diálogo de sugestão do AS693 era Mebnar 7%, Steel 12%, Cuprica 97%; o nosso `OrbResource.Abundance` dá 5%, 9% e 97%, **igual ao painel do próprio asteroide no jogo** (2026-11-26). Então o nosso número é o do jogo; o diálogo mostra outro valor (talvez com algum bônus de mineração, ou guardado de quando a sugestão foi feita). Não investigado.

## Tabela de suprimento (regra do jogo)

Reconstruída em 2026-11-26 e conferida com o jogo (Fuel 1/0/0, Construction 15/0/1, Luxury 27/8/1):
- Tempo de estoque = estoque / (consumo - produção), em tempo de jogo. Um ano de jogo = 600 s na velocidade 1 (600.000 unidades de data; as taxas são por segundo). Adequate: mais de 1 ano, ou produção cobre o consumo; Low: menos de 1 ano; Critical: menos de 3 meses (tooltip do jogo: `less than 3 months supply`) ou sem estoque.
- Recursos de construção também ficam Critical com `Very low excess supply at spaceports`: estoque abaixo do nível a manter (`CalculateTotalStockLevels`) e produção menor que o consumo (Carbonite, 1.014 contra 1.460, sem produção). O Steel, abaixo do nível mas produzindo mais do que usa, fica Adequate.
- **Corrigido em 2026-12-21** (dois prints, o segundo com o jogo pausado): combustível e construção são Critical quando o estoque **nas colônias** (`Colony.Cargo`, dividido com o espaçoporto) fica abaixo do nível a manter, mesmo com a produção cobrindo o gasto; o que está nas estações de mineração não conta. 0/0/1 e 14/0/2 (Caslon 20.445 < 52.193, Silicon 3.968 < 4.129, Hexodorium 1.032 < 1.049), depois 0/0/1 e 16/0/0 (os níveis dos dois últimos caíram). O caso do Steel de 26/11 (item acima) não foi reconferido com esta regra.
- Luxury conta só os que têm demanda ou estoque: depósito conhecido não basta (o Overview contava 44, o jogo 41).
- **Em aberto:** o jogo mostrou 1 Low onde a nossa regra dá Critical. Suspeitos: Escamas de Shudasta (estoque zero, estação em obra cobre a demanda: `SurplusWithBuilding` > 0, `RateMet` true) ou Pelo de Caguar (93 em estoque, 88 s). Decidir com um print de outro momento.
- Não servem: comparar só produção e demanda (daria 31 luxos críticos); somar o gasto das obras (`ResourceRatesUnderConstruction`) quebra o Luxury; `DetermineCriticalResourceShortages()` veio vazio.
- O `On Hand` de 488 da tela `Resources & Stock Levels` é de um lugar; o tooltip `Stockpile` da lista dá o total (1.446). `CalculateTotalCargoLevels` inclui a carga nas naves; o mod agora manda também colônias + bases (`onHand`) e naves (`onShips`).
## Publicação
- O DW2 Mod Launcher publica a pasta inteira do mod em `mods\<nome>`, inclusive arquivos que não vieram do build (2026-11-27: o `overview.json` de desenvolvimento foi para a Workshop da 0.1.0 à 0.1.3). Nada de configuração local dentro da pasta do mod.
- A Steam recusa descrição da Workshop com mais de 8000 caracteres: o launcher diz `Steam returned k_EResultInvalidParam (8)` / `Steam rejected a field (title, description, or content)` (0.2.0-alpha, 2026-11-29, com 8780). O `install.ps1` avisa acima de 7900.
- A cópia da Workshop fica em `steamapps\workshop\content\1531540\<id>` (a pasta `web` vai junto); o `mods.json` a lista como `steam/<id>`.

## Galáxia (o que o império conhece)

Levantado em 2026-11-29 por descompilação e testado no jogo (save com 707 sistemas).

| O quê | Onde | Estado |
|---|---|---|
| Sistemas | `Galaxy.Systems` (`StarSystem`: `SystemId`, `Name`, `GalaxyX`/`GalaxyY`, `Star`, `GetOrbs()`, `MajorOrbs`). As coordenadas são enormes: galáxia de 1.200.000.000 de lado (`Galaxy.SizeX`/`SizeY`); em SVG passam do que a precisão aguenta, a página converte para ~10.000 unidades | confirmado |
| Sistemas conhecidos | `Empire.VisibilityMap.GetKnownSystems(galaxy)`: 58 de 707. Os outros 649 têm `GetSystemVisibilityStatus` = `Unexplored`; o mapa do jogo mostra todas as estrelas, só com o nome (Leandro, 2026-11-29). Os conhecidos: `Explored` (37) ou `Visible` (21, em vista agora) | confirmado |
| Dono como o império sabe | `StarSystem.GetSystemEmpireIdFromKnownColonies(empire, includeIndependent, useSystemExplorationLevel, forceColonyEvaluation)` (usado com true, true, false); `StarSystem.EmpireId` é o dono de verdade, não usado | confirmado (The Volts 21, Kurbus 20, Lyras 4, sem dono 13) |
| Colônias e bases conhecidas | `StarSystem.GetKnownColonies(galaxy, empire)`, `StarSystem.GetKnownBases(empire)` (as próprias entram à parte); `VisibilityMap.GetKnownColonies`, `GetKnownBasesAsShips` e `CheckBaseKnown` também existem | confirmado |
| Orbes explorados | `ExplorationMap.CheckExplorationLevel(orb)` ≥ 1 (o mod esconde os de nível 0, menos a estrela). Níveis vistos: 1, 2, 5, 10, 15, 25 e valores altos nas colônias (194 em Goma); a qualidade só aparece com nível ≥ 1 | confirmado; o significado de cada nível não foi levantado |
| Hierarquia | `Orb.ParentId`: a lua aponta para o planeta, planetas e asteroides para a estrela; `Orb.Category` (Star, Planet, Moon, Asteroid) | confirmado |
| Ruínas e maravilhas | `StarSystem.GetRuinsWonders(empire)` (`PlanetaryFacility`: `ParentOrbId`, `Investigated`) | confirmado (3 em Kintaris) |
| Sistemas perigosos | `Empire.DangerousSystems` | lido |
| Cores dos impérios | `Empire.PrimaryColor` quase preta em alguns (Kurbus #1a2529, Lyras #171f26, piratas #303030); `SecondaryColor` veio vazia em todos (alfa 0, ou a leitura falhou; não investigado). A página clareia a primária mantendo o tom | confirmado |
| Seleção do jogo | `ScaledRenderer.SelectedObject` (object): Orb, Ship, Fleet...; o tipo de cada seleção nova vai para o log ("the game's selection is a ..."). Clicar na estrela de um sistema seleciona o Orb da estrela (Puros Veda); planeta e lua também vêm como Orb; nave como Ship. Clicar no **nome** do sistema (o cartucho no mapa) não seleciona nada (`SelectedObject` e `UserInterfaceController.SelectionPanel.Item` vazios): o sistema fica no painel de resumo de baixo, `DWRendererBase.SystemSummary.System` (estático, em DistantWorlds2), que o mod usa quando não há seleção. Não verificado se esse painel acompanha a câmera sem nada selecionado | confirmado (2026-11-29) |
| Missão da frota | `Fleet.Mission` (`ShipMission`, null ou Undefined = "No mission"); texto com `TextHelper.ResolveMissionDescription(galaxy, empire, fleet.LeadShip, mission)` dá "Guard Yaga 3 Mining Station", igual à lista de frotas do jogo | confirmado (2026-11-29) |
| Nave junto de qual orbe | `StellarObject.GetNearestOrb(galaxy, false, true, out _)`: a frota parada em Yaga 3 deu Yaga 3 | confirmado |
| Posições dentro do sistema | `StellarObject.GalaxyX/GalaxyY` de orbes, bases e naves (os orbes andam na órbita), `Orb.OrbitalDistance`; destino atual de uma nave: `ShipMission.GetCurrentTarget(galaxy)` | lido; a escala de um sistema contra a distância entre estrelas a conferir no jogo |
| Localização | `StellarObject.LocationId`: um planeta e os asteroides que orbitam em volta dele formam uma localização (Kintaris 6 + 21 asteroides); o painel de resumo do jogo mostra a localização (lá: 2 estações, uma num asteroide, 2 mineradoras, 1 cargueiro), não só o planeta | confirmado (2026-11-29) |
| Escala de um sistema | Kintaris tem raio de ~1,1 milhão de unidades contra ~400 milhões da parte conhecida da galáxia: o mapa do sistema é ampliado; em SVG, geometria minúscula com coordenadas grandes perde precisão (círculos viram polígonos), por isso ele é desenhado em pixels | confirmado |
| Encontrado e não usado | `VisibilityMap.SystemResources` (recursos por sistema), `SystemThreats`, `RuinsWonders`, `PotentialColonyInSystem`; `StarSystem.GetVisibleShips`, `GetFleets(empire)`; `ScaledRenderer.ZoomToSystem(star, ...)` | só nomes |
| Quanto foi explorado | O jogo mostra por lugar "Exploration Level: N" e, quando acabou, o ícone verde com "(Completely Explored)"; há também "Unknown items present" ("Survey or scan at higher levels to reveal them"); por sistema, o overlay de exploração (verde = todos os lugares explorados ao menos no básico, amarelo = algum inexplorado) e a contagem Fully / Partially Explored Systems. Candidatos: `ExplorationMap.CountExploredSystems(galaxy, empire, out full, out partial, out unexplored)`, `GetLowestLevelForSystem`, `GetSystemAverageLevel`, `CheckSystemHasUnknownItems`, `CheckSystemHasUninvestigatedRuins`, `CheckLocationHasUnknownItems(locationId)`, e por orbe `Orb.CheckHasUnknownItems(empire)`. Sonda: `GET /api/probe/exploration[?system=nome]` (`src/ExplorationProbe.cs`). Partida nova (2026-12-02), só o Danuur conhecido: 0 completo, 1 parcial, 706 inexplorados; 182 orbes no nível 1, 14 no 15, Mooca no 24; `CheckHasUnknownItems` falso em todos. No jogo: Danuur 7 (nível 1) mostra só "Nível de Exploração: 1" com ícone simples; Zoudegles (15) e Mooca (24) o ícone verde de completo. O nível não é a regra (o Leandro viu lugares acima disso sem estar completos): o provável é "completo" = varrido e sem itens desconhecidos ao alcance, por isso falta ver um caso de "Unknown items present". **Regra achada (2026-12-02, sonda com `Orb.CheckHiddenItemsBetweenExplorationLevels(empire, nível, 255)`):** "Completely Explored" = nível acima de 1 (varrido) **e** nada escondido acima do nível. Conferido: Danuur 7 (1, escondido) e AU936 (1, nada escondido) mostram só o nível; Zoudegles (15) e Mooca (24), nada escondido, mostram o ícone verde. Depois de "Analisar" (Survey) com a nave de exploração, o AU936 foi para 15, nada escondido, e ganhou o ícone verde (o nível da varredura dessa nave é 15). `CheckHasUnknownItems` (com e sem nível) deu falso em todos, sem erro: não é o que decide. Segundo um fórum, os itens ficam em níveis sorteados por lugar, quase todos até ~100 (já viram 103). Na página: `complete` por orbe em `/api/system` (falso = bússola discreta depois do nome na Galáxia; nulo nas estrelas e se a chamada falhar). O nível 15 é o "Survey Amount" / "Maximum Survey Level" do sensor da nave de exploração. Falta: se o limite é mesmo "acima de 1" (não vimos lugares nos níveis 2 a 14) e um caso de "Unknown items present" | confirmado em parte |

## Referência (definições do jogo)

Levantado em 2026-11-29 por reflexão nos assemblies e testado no jogo (save com mods Refreshed).

| O quê | Onde | Estado |
|---|---|---|
| Recursos, tipos de planeta, raças da partida | `Galaxy.Resources`, `Galaxy.OrbTypes`, `Galaxy.Races` (cópias da galáxia, vão no save); os estáticos carregados de `data` e mods são `Galaxy.ResourcesStatic`, `OrbTypesStatic`, `RacesStatic` (`CopyStaticBaseDataToGalaxyInstance` copia uns para os outros) | confirmado: 79 recursos, 40 tipos, 23 raças, iguais aos estáticos |
| Governos, componentes | só estáticos: `Galaxy.GovernmentTypesStatic` (14, incluindo Pirate Raider, Zombie Hive e a IA do Planet Destroyer), `Galaxy.ComponentsStatic` (372) | confirmado |
| Outros estáticos para depois | `ArtifactsStatic`, `SpaceItemTypesStatic`, `PlanetaryFacilitiesStatic`, `ResearchProjectsStatic`, `TroopDefinitionsStatic`, `CreatureTypesStatic`, `ShipHullsStatic` | só nomes |
| Categoria do recurso | `Resource.IsFuel`, `IsConstruction`, `IsLuxury`, `IsHighValue` (16 de construção, 1 combustível, 62 luxos) | confirmado |
| Onde o recurso ocorre | `OrbType.PossibleResources` (`ResourcePrevalence`: `Prevalence`, `AbundanceMinimum`, `AbundanceMaximum`, de 0 a 1) | confirmado |
| Quem usa | `ComponentDefinition.ResourcesRequired` (Mebnar: 98 componentes) | confirmado |
| Texto de bônus | `TextHelper.ResolveDescription(Bonus)`: "+26% Colony Development" | confirmado |
| Raças | `TextHelper.ResolveRaceSummary(race)` dá as linhas "Aggression: +20% (Aggressive)" e depois os bônus; `GenerateRaceCharacteristics` só traz as palavras ("Aggressive"). `FeatureExplanations` (raça e governo) usa a marcação `[HL]` | confirmado |
| Habitabilidade | `Race.GetOrbSuitabilityModifiers(orbTypeId)` e `GetOrbMinimumColonizationSuitability(orbTypeId)` (padrão 0,5); regra do Galactopedia (Colonization.txt): adequação = (qualidade − mínimo) + modificador. Valores de base, sem a pesquisa de colonização do império | confirmado (Human +15 em Continental) |
| Império | `Empire.DominantRaceId`, `GovernmentId`, `GetColonyRaces()` (`Population`: `RaceId`, `Amount`) | confirmado |
| Galactopedia | os tópicos ficam em `UserInterfaceController.GalactopediaDialog.Topics` (`GalactopediaTopic`: `Title`, `Text`, `Category`, `RelatedTopics`); antes de abrir o Galactopedia no jogo a lista vem **vazia**, então o mod lê `data\Galactopedia\GameConcepts` e `GameScreens` (105 arquivos) e `Hints_eng.txt`. Tópicos acrescentados por outros mods só apareceriam pela lista do jogo | confirmado (vazia); com o diálogo aberto, não testado |
| Codificação dos textos | os arquivos misturam UTF-8 (com e sem BOM) e Windows-1252; o mod tenta UTF-8 estrito e cai para 1252. Marcação: `[H2] [H3] [B] [HL] [ULI] [OLI] [WARN] [BAD] [GOOD]`, sempre numa linha; as descrições do XML trazem `\n` literal | confirmado |
| Custo | catálogo em 11 ms no jogo + 12 ms para os artigos, 533 KB de JSON, feito uma vez por partida carregada | medido |
| Componentes | `ComponentDefinition`: `Category`, `Family`, `Size`, `Price`, `IsFighterOnly`, `Bonuses`, `ResourcesRequired`, `Values` (`ComponentStatsList`, um `ComponentStats` por nível de tecnologia). `TextHelper.ResolveDescription(stats, galaxy, out labels, out values, out _, out _)` dá os rótulos e valores como o jogo mostra ("Damage" = "90.00 (9.90/sec)", "Range" = "2500"). `Description` vem vazia nos 372. `ComponentDefinition.ResolveComponentCategoryDescription(category)` dá um texto de alguns parágrafos por categoria | confirmado |
| Pesquisa | `Galaxy.ResearchProjectsStatic` (831 projetos): `Name`, `Size`, `Components` (`Component`: `ComponentId` e `Level`, 0 = libera o componente, 1+ = melhora), `EmpireBonuses`, `PlanetaryFacilityIds`, `ShipHulls`. `Description` vem vazia em todos: os 80 `<Description>` do XML são de fatores de diplomacia dentro dos projetos, não dos projetos | confirmado |
| Pesquisa do império | `Empire.Research.Projects` (`ResearchProject`): `Researched`, `Enabled` (falso = fechado para o império), `Progress`/`ProgressRatio`, `ShipHullIdsResolved` (os cascos que o projeto dá para este império), `ResolveBenefitDescription(galaxy, sep)` (o texto do jogo do que ele dá). `LatestProjects` são só os 30 mais recentes. No save de teste: 45 pesquisados, 15 começados, 126 fechados | confirmado |
| Página de pesquisa (ilspy, 2026-12-03) | Painel do jogo: real = `Empire.CalculateResearchPoints(true, true, out pop, out labs, out funding, out fundingMax, out fundingAvailable)`, potencial = `CalculateResearchPointsMaximum(true, out pop, out labs)`; o que falta por verba = `CalculateUnutilizedResearchFromFunding(true)`, `CalculateResearchFundingCostPerPoint()`. Bônus: `DetermineResearchBonuses(true, true)` (`Bonus.Sources`/`SourceAmounts`), por categoria `CalculateResearchBonusesForCategory(cat, true, true)`. Projeto: `CalculateDaysToResearch(p, true, true, out _)`, `p.CalculateCrashResearchProgramCost`/`CalculateCrashResearchBonusRange`, `CrashAttempts`, `CalculateOthersResearchedRatio`, `Empire.CalculateResearchSpeedupForCommon`, `Definition.InitiationCost` (`Price`), `RepeatCount`/`RepeatableTechLimit`, `Definition.GetFirstComponentCategory(galaxy)`, `ResearchSystem.CanEmpireResearch(..., out problems)`. Grupos da árvore: `ResearchTree.GroupCategories`/`GroupCategoryNames`, `GetGroupCategory(cat, out name)` (`UserInterfaceController.ResearchScreen`). Recomendação: `ResearchTree.RecommendNextProject` (botão), `SuggestedProject`, `RefreshSuggestedProject()`; `Empire.SelectNextResearchProject(next, enforce, randomize, considerQueue)`. Caminho: `ResearchSystem.ResolveShortestPathToProjectFromResearched(p, galaxy, empire, enforce, includeQueue, mustBeVisible, addPrerequisites)`. Fila: `Empire.ExecuteTaskSetResearchQueue(ResearchProjectList)`. Outros: `Empire.ResearchStations`, `ResearchTargets` (`PrioritizedTarget.StellarObject`), `QueuedResearchTargets`, `ResearchSystem.BestComponentsPerCategory` (índice = `ComponentCategory`), `ResolveUncommonLatestProjects`, `CanSpendScientistCrashBreakthrough`/`CriticalFailure` | no jogo (2026-12-03): potencial 84 e real 79,78 batem com o painel (84/80); a verba sobrando aparece como `funding` < `fundingMax` (`CalculateUnutilizedResearchFromFunding` deu 0); `CalculateResearchBonusesForCategory` devolve fator (1,2 = +20%); grupos vêm da tela quando ela já abriu, senão da árvore feita pelo mod; o primeiro grupo ("TODOS OS PROJETOS") tem só `Undefined`; `GetOrbBonusesForBase` traz os bônus das estações; `SuggestedProject` vazio sem clicar no botão, e `SelectNextResearchProject` com a fila devolve o projeto já em pesquisa; `ExecuteTaskSetResearchQueue(lista)` **não mudou a fila** (corpo vazio no disco; pedido de 2, ficou 1); editar `ResearchQueue` direto (Clear + Add) funcionou e a fila ficou; `ResolveShortestPathToProjectFromResearched` dá caminho vazio para um projeto já disponível |
| Árvore e estações de pesquisa (2026-12-03) | Árvore: `ResearchProject.ParentProjects` (basta um) e `PrerequisiteProjects` (todos), `Definition.Column` (tier) e `Definition.Row`; grupos pela célula da tela (`_CellCategories[Column][_ProjectDisplayRows[Row]]`). Estações: `Empire.ResearchStations`, `Ship.Role`, `Ship.Summary.Research`, `Ship.CalculateTotalResearch()`, `Ship.GetDesign().Summary.Research`, `IsUnderConstructionOrRepair` | no jogo: os grupos pela célula batem com o jogo (Construção tem duas faixas na tela, uma lista só aqui); as setas do jogo são pré-requisitos (`ParentProjects` veio vazio em todos os 88); só os visíveis (pesquisados, fila e disponíveis) vêm, nenhum bloqueado; a lista de estações do jogo inclui toda base com laboratório (porto espacial também); logo depois de carregar, `ResearchStations` pode faltar uma estação e `Summary.Research` lê baixo (14,4 → 16,8 com o jogo rodando); em construção, `Summary` e `CalculateTotalResearch` dão 0 e o design dá o valor pronto (28, o jogo mostrava 17) |
| Cascos | `ResearchProjectDefinition.ShipHulls` só diz papel e nível (`ShipHullReference`); o casco é de cada raça, em `Galaxy.ShipHullsStatic` (781): `Name`, `RaceId`, `Role`, `Level`, `Size`/`MaximumSize`, `EngineLimit` (-1 nas bases), `BaseCost`, defesas, `Bonuses`, `ResourcesRequired`, `ComponentBays`; `TextHelper.ResolveDescription(bays, engineLimit, out labels, out values)` dá "Weapon = 18 Standard, 7 Large". O Planet Destroyer só existe para a Berserk AI | confirmado |
| Instalações planetárias | `Galaxy.PlanetaryFacilitiesStatic` (106): `Name`, `BuildCost` (`Price`, texto com `TextHelper.ResolveDescription(price, sep)`), `MaintenanceCost`, `ItemBonuses`, `EmpireBonuses`, limites por império e galáxia; `Description` vazia | confirmado |
| Campo de um projeto | o jogo não tem; o mod deriva do que o projeto traz: o compartimento do primeiro componente (`ComponentBay.ResolveBayTypeForComponentCategory`: Weapon, Defense, Engine, Sensor, Hangar, General), senão cascos, instalações, colonização, tropas, diplomacia, bônus | decisão do mod |
| Ícones das coisas | `Resource.GetImage()`, `OrbType.GetImage()`, `Race.GetImage()`, `Artifact.GetImage()` dão a `Stride.Graphics.Texture` carregada; `Texture.Save(game.GraphicsContext.CommandList, stream, ImageFileType.Png)` deveria gerar PNG (precisa referenciar `Stride.dll`); `Government` só tem `ImageFilename`. Não usado: o Leandro achou desnecessário (2026-11-29) | só nomes, não testado |

## Diplomacia

Levantado em 2026-11-29 por descompilação, pela ajuda do jogo (Galactopedia, `GameScreens\Diplomacy - Diplomatic Relations.txt`) e conferido contra o painel de diplomacia do jogo (Kurbus Domain e Lyras Consortium, save de teste).

| O quê | Onde | Estado |
|---|---|---|
| Relações | `Empire.Relations` (`EmpireRelationList` de `EmpireRelation`): `HaveMet`, `OtherEmpireId`, `OtherIndependentColonyOrbId` (> 0 = colônia independente), `GetOtherEmpire(galaxy)`, `GetOtherRelation(galaxy)` (a relação do outro lado) | confirmado |
| Quem sente o quê | a relação X→Y tem em `FactorsCurrent.OverallEvaluation` o que **X** sente por Y. "Neutral with us (-7)" do Kurbus = `ours.GetOtherRelation(galaxy).FactorsCurrent` (-7,34); os fatores dela são os do painel ("We distrust you because of our limited experience with you") | confirmado |
| Palavra do jogo | `TextHelper.ResolveDescriptionDiplomaticEvaluation(level)` (Neutral, Angry, Furious...); reputação: `ResolveDescriptionReputation`; cansaço de guerra: `ResolveDescriptionWarWeariness` | confirmado |
| Tendência | `EmpireRelationFactors.ProjectFutureEvaluation(1f)` − nível atual: Kurbus -7,34 → -7,07 = "+0.3", Lyras -5,57 → -3,59 = "+2.0", iguais ao jogo | confirmado |
| Fatores | `FactorsCurrent.GetAllAsIncidentFactors(galaxy, empireDaRelação)` e `TextHelper.ResolveDescription(lista, out labels, out formatted, out values)` dão as linhas do painel. Tendência por fator: os incidentes (`IncidentFactors`: `Amount`, `DecayRate`, `TargetValue`; o texto com `ResolveDescriptionFull`) andam até o alvo na taxa de decaimento por ano ("distrust" -0,31, decay 2, alvo 0: "+0.3" no jogo) | confirmado |
| Tratados | `ResolveTreatyDescription(false)` dá o texto do jogo ("Peace, Non Aggression Treaty"); só "Peace" = "(No Treaties)" no painel. `GetTreatiesAsTypeList(true, false, true)` deu só "Hostile" para todos: não serve | confirmado |
| Estratégia | `EmpireRelation.Strategy` (`DiplomaticStrategy`), `StrategyIsManuallyControlled`; texto e explicação: `TextHelper.ResolveDescription(strategy)`, `ResolveDescriptionDiplomaticStrategyExplanation` | confirmado ("Conquer") |
| Empire Info | é o que o império do jogador **sabe**: Kurbus 3 colônias, 5769M, $112K, pesquisa 166, militar 0; Lyras 0, 0M, $0K, pesquisa 62-65, militar 0 (Lyras tem 2 colônias e 5,5 bi de verdade). Colônias = `EmpireRelation.GetKnownColonies(galaxy, empireDoJogador)`, população = a delas, dinheiro = receita anual delas com custos de suporte (`Colony.CalculateAnnualRevenue(orb, dono, corrupção, true)`, igual a `EmpireRelationList.CalculateKnownEconomy`: Kurbus 111.558), militar = `EmpireRelation.CalculateKnownMilitaryStrength(galaxy)` (só naves militares vistas). `GetColonyRaces()` dá a população real por raça (o jogo a mostra no mouse sobre a raça) | confirmado (2026-11-29), menos a pesquisa |
| Pesquisa no Empire Info | não achada: Kurbus 166 no jogo nas duas vezes, e `CalculateResearchPoints(true, true)` deu 166,05 numa leitura e 205,95 noutra; Lyras 62-65 contra 75,3 (com bônus) e 63,5 (sem). Candidatos lidos: com e sem bônus, da população, dos laboratórios, máximo | a investigar |
| "This faction can supply our resource shortages" | a regra: os recursos que nós não produzimos mais do que usamos (`Empire.CalculateResourceRateSurplus(id, false)` ≤ 0, o `surplus` da aba Resources) e que eles têm de sobra (`galaxy.Resources.GetShortage(eles)` < 0; `GetShortage` = demanda − oferta, negativo = sobra). Nekros Stone entra com estoque alto porque o nosso surplus é −0,10; Hexodorium fica fora com +1,40; Darkhul, Gravillex e Wiconium saem do Kurbus porque o `GetShortage` dele é positivo. Bate com os dois painéis (Kurbus: Nekros, Dyrillium e 8 luxos; Lyras: Nekros e 6 luxos), grupo por grupo; a ordem dentro do grupo difere. Não serviram: estoque zero, a regra da aba Resources, `ResourcesKnown`, `Empire.ResourceShortages` (vazia), o excedente sobre o nível a manter | confirmado (2026-11-29) |
| Não servem | `Empire.CalculateKnownStrength` (Kurbus 1,96 bi, Lyras 12.895, o próprio 1,3 bi: outra escala); `Economy.Money`, `CalculateAnnualIncomeState`/`Private` para o dinheiro | confirmado |
| Comércio | `Economy.GetTradeIncomeAllPeriods(id)` = "Our Trade Income", `GetTradeExpenseAllPeriods(id)` = "Their Trade Income" (12.488, 5 anos); `EmpireRelation.TradeBonus` = "Trade Bonus Level" | confirmado |
| Relação com os outros | o painel mostra, para cada outro que conhecemos (colônias independentes incluídas, The Hive não), os tratados e o que **o outro** sente pelo império aberto: "Fearsome Intruders, Angry (-46)" = relação Intruders→Kurbus. A do Kurbus pelos Intruders é -4.210 (Furious) | confirmado |
| Tipos | `Empire.IsPirate`; `EmpireRelation.IsMenace(galaxy)` (The Hive); a lista do jogo mostra "Empires only" por padrão (2 de 9 no save de teste) | confirmado |
| Histórico do sentimento | `EmpireRelation.Factors` (um `EmpireRelationFactors` por período, `LastFactorYear`) | lido, não usado |
| `ResolveTradeableItems` | com `enforceRelationLevelLimits` true devolveu texto vazio; com false, mapas e contatos ("Galaxy Map", "Contact ..."): é o que se pode negociar, não o que eles fornecem | lido |
| Colônias independentes | relações do jogador com `OtherIndependentColonyOrbId` > 0 (Ecevuil, Pantu: "Restricted Trade Agreement"); `GetOtherRelation` dá o que a colônia sente; população em `Orb.Colony.Population` | confirmado |
| Custo | 9 facções e 1 colônia independente: 13 ms na primeira leitura, 2 ms com o cache de 3 s | medido |
| Facção que some | uma facção pirata eliminada (Fearsome Intruders, id 16) sai de `Galaxy.Empires` ativos e `GetOtherEmpire` deixa de achá-la: o nome some junto. O histórico guarda nome, cor e tipo em `history\<jogo>.names.json` desde 2026-11-29 | visto (2026-11-29) |
| Condições de vitória | a tela do jogo (Victory Conditions Progress) mostra os impérios que o jogador conhece: `VictoryCondition.GenerateVictoryConditionProgresses(galaxy, galaxy.GlobalVictoryConditions, true)` dá um `VictoryConditionSetProgress` por império: `TotalProgress` (Kurbus 0,20 = "19%" na tela, arredondado), `EconomyPercent`/`PopulationPercent`/`TerritoryPercent` = a fatia da galáxia (0,09: "8% of galaxy total"), `*Progress` = fatia / alvo (alvo 75%), `GetProgressAll` = a parte no total (0,03 = "3/25%"); `VictoryConditionsProgress` = as metas da raça (`ProgressTotalPortion` = peso × progresso: "Control the most Ruins" 0,3 com 100%; `ThisProgress`; `Detail` = "3 ruins controlled"; `BestEmpireId`; texto com `TextHelper.ResolveDescription(galaxy, empire, condition)`). `GlobalVictoryConditions.VictoryThresholdPercentage` = 0,7 ("Victory Threshold: 70%"). O peso da meta (`Condition.Proportion`) ainda não vai para a página | confirmado (2026-11-29) |
| Inimigos de uma facção | O tooltip do jogo no fator "We are concerned at your friendship with our enemies" é "Their Enemies: The Volts, Mortalen Territory, Alurthas Territory, Lyras Consortium, Haakonish Corporation, Dirty Moon Warriors, Adomar Marauders" (print do Leandro, 2026-11-30). A regra antiga do mod (quem os odeia, abaixo de −10, e só com tratado nosso) errou: listou Liberated of the Stars (−86) e Murderous Storm (−78), que não estão no tooltip. O jogo tem `EmpireRelationList.GetEnemies(galaxy, mutualEvaluationLevel)` e `EmpireRelation.IsEnemy(galaxy, nível)`. O mod usa `other.Relations.GetEnemies(galaxy, −10)` (`enemies` no `/api/diplomacy`). O log "Enemies of X" dá a lista nos níveis −50 a 10: a do Kurbus é a mesma em todos (The Volts, que é o jogador, Lyras Consortium, Adomar Marauders), e os outros quatro do tooltip são facções que o jogador ainda não encontrou. Por isso a lista vai com nome e `met`, inclusive para quem não foi encontrado. Na Lyras, só o −50 muda o resultado; o nível exato do jogo segue sem confirmação, mas entre −25 e 10 o resultado é o mesmo. O fator vem de `EmpireRelationFactors.RelationshipWithEnemiesPositive` | confirmado (2026-11-30) |

## Eventos de colônia

Levantado em 2026-11-29 e conferido contra o tooltip do jogo (praga na Goma).

| O quê | Onde | Estado |
|---|---|---|
| Eventos | `Colony.Events` (`ColonyEvent`: `ColonyEventDefinitionId`, `StartDate`, `EndDate`, `Active`, `IsCurrent(starDate)`, `EventValueFactor`, `Event` = a definição). `CalculateTimeRemaining` em segundos de jogo (1.397 = 2,33 anos, igual a `(EndDate - hoje) / YearDateUnits`) | confirmado |
| Definição | `ColonyEventDefinition`: `Name`, `Description` (com `
` literal), `Type` (`ColonyEventType`: Undefined, Plague, Disaster), `DurationMinimum`/`Maximum` em anos (4-5 = "Typically lasts 4-5 years"), `ColonyHappiness` (-15), `PopulationAmount` (-0,1 = -10%/ano), `PlagueCuringFactor` (1,5 = "Plague Curing Difficulty +50%"), `SpreadToOtherColoniesChance`, `Bonuses`. Definições em `dataColonyEventDefinitions*.xml` | confirmado |
| Efeitos como o jogo | `TextHelper.ResolveDescription(evento, definição, fator, galaxy, 1f, out labels, out formatted, out values)`. Com o `EventValueFactor` do evento (-1 na praga) todos os sinais saem invertidos ("Colony Happiness 15"); com fator 1 batem com o tooltip | confirmado (a página corrige; o servidor passa 1 a partir da próxima instalação) |
| Chance de cura | o tooltip diz "Early Cure Chance: 3% per year"; `Colony.CalculatePlagueCuringChance(empire, definitionId)` deu 0 | a investigar |

## Projetos (tela de projeto do jogo)

Levantado em 2026-12-18 com a sonda `/api/probe/design?name=<projeto>` ou `?ship=<nave>` (`src/DesignProbe.cs`) e conferido contra a tela de projeto (SSP-17, Porto Espacial Pequeno; Battleaxe, Destroyer da Deadly Sun): todos os números abaixo bateram.

| O quê | Onde | Estado |
|---|---|---|
| Valores prontos | `Design.Summary` (`ShipSummary`, ~140 campos): `Size`, `HullSize`, `CrewRequired`/`CrewCapacity`, `BuildCost`, velocidades (`CruiseSpeed`, `TopSpeed`, `HyperDriveSpeed`, `TurnRate`, `AccelerationRate`), salto (`HyperDriveJumpRange`, `JumpAccuracy`, `JumpInitiationTime`, `BlockingInsulation`), `ShieldCapacity`, `ShieldRechargeRate`, `DamageReduction`, `DamageRepairRate`, `ArmorStrength`, `ArmorReactive`, `IonDefense`, armas (`WeaponLongestRange`, `WeaponDamageRateZeroRange`/`LongestRange`, `WeaponPointDefenseRange`), energia (`ReactorEnergyOutputPerSecond`, `ReactorEnergyStorageCapacity`, `StaticEnergyConsumption`, `EnergyCollection`), `MedicalCapacity`, `RecreationCapacity`, `MaintenanceSavings`, `Research`, carga, caças | confirmado |
| Com o império | O resumo guardado tem os bônus do casco, **não** os do império. A tela mostra com os dois: `Design.Clone(galaxy)` e `copy.ReDefine(galaxy, empire, bonus)` com `bonus` = `ShipHull.Bonuses` + `Empire.BonusesDerived` (o projeto real não muda). Só com o império, o casco some (SSP-17: alcance 3.600 → 1.800, recarga 4,5 → 1,8). Uma nave construída (`Ship.Summary`) já vem assim: a Deadly Sun diferia do projeto só nos bônus do império (Mira 0,15 → 0,165, Contramedidas, Controle de Danos, Reparo, economia de manutenção, hangar) | confirmado pela conta; a sonda ainda não roda casco + império direto |
| Arma por arma | `Design.Weapons` (`WeaponList`): cada `Weapon` tem `Range`, `InterceptRange`, `Damage`, `FireRate`, `EnergyPerShot` e o componente (`Component.Category`: `WeaponIntercept` = defesa pontual, `WeaponBombard`...). `WeaponList.MaximumEnergyUsage` é o "Max Energy" das armas. O gráfico da tela é o dano por segundo contra a distância (a faixa afina com o alcance): `WeaponList.GetDamageRateAtRange(distância, energia do reator, soBombardeio)` por tipo de arma; o modal amostra 32 pontos | a conferir na tela (energia máx. deu 19,6 contra 12,6 da tela no SSP-17 v2) |
| Avaliação | `ShipSummary.CalculateAttack(empire, galaxy, role, design.Weapons, bonus, true, FighterCapacity)` e `CalculateDefense(...)` sobre o resumo com casco + império: SSP-17 26,8 / 116,8, Battleaxe 81,9 / 69,0. O `bonus` passado ao método não muda nada (as quatro listas testadas deram igual); o que conta é o resumo. Velocidade e Manobra = `CalculateSpeedManeuvering()` (9,5), Scanners = `CalculateScanners()` (21,1) | confirmado |
| Manutenção | `MaintenanceCost / (1 + MaintenanceSavings)`, com a economia já com o império: SSP-17 243,8 / 1,276 = 191 (tela 191, 28%); Battleaxe 535,08 / 1,259 = 425 (tela 425, 26%; `Ship.GetMaintenanceCost()` da Deadly Sun 425,03). `Design.CalculateCosts` devolve os 243,8 sem desconto | confirmado |
| Casco | `ShipHull` (`Design.GetShipHull(galaxy)`): `ArmorReactiveRating`, `IonDefense`, `TargetingBonus` (Mira +50% no porto), `Bonuses` (porto: +100% alcance das armas, +150% recarga de escudos; Destroyer: +10% velocidade) | confirmado |
| Bônus completos | Os do casco mais os do império que valem para o projeto: o porto mostra Pesquisa e construção de naves, o Destroyer mostra Força de Abordagem e economia de naves militares. A regra do jogo não é legível (a tela desenha com `UserInterfaceHelper.DrawShipSummary(..., bonuses, ...)` e a lista vem pronta). O mod usa `Bonus.ShipRelatedTypes` (lista estática do jogo) e guarda só o que o projeto tem: Pesquisa com laboratório, Abordagem com cápsula, Mineração com extrator, Construção de Naves com estaleiro, manutenção militar só em militar não base, velocidade só em quem anda. Dá a lista da tela nos dois projetos; Defesa contra Abordagem e Renda com Comércio ficam de fora (a tela não mostrou) | aproximado (`src/DesignView.cs`) |
| O que a tela desenha | Sonda `/api/probe/designscreen` (prefixo em `UserInterfaceHelper.DrawShipSummary`, a sobrecarga que recebe o `Design`): o designer desenha uma cópia de trabalho (id 2147483647) cujo resumo é **igual** ao do modal (clone + ReDefine com casco + império), campo a campo; armas e energia máx. (19,6) iguais. A lista de bônus que a tela recebe é a do modal mais Renda com Comércio (o porto tem Centro de Comércio). O Bônus Comercial da tela é `TradeBonuses` × (1 + Renda com Comércio): 0,334 × 1,113 = 37% | confirmado (SSP-17 v2, 2026-12-18) |
| Combustível | `CalculateMaximumFuelRange()` sem parâmetros deu 629.524.900 no Battleaxe; a tela de nave mostrou "Fuel Range 191M" noutro projeto. Unidade e conta não conferidas | a investigar |

## Comércio de recursos (Lone Pirate, Shadow Rising)

Levantado em 2026-12-19 por descompilação e pela sonda `/api/probe/trade`, conferido contra o painel "Contratos, Comércio, Ameaças" e a janela "Negociar Recursos" (prints do Leandro: Calandes 1 e Belarion).

| O quê | Como | Estado |
|---|---|---|
| Só no Lone Pirate | `Empire.IsLonePirate`; o Overview mostra os mercados só quando é verdadeiro | confirmado |
| Pontos de comércio | `Empire.ResolveResourceTradingPoints(resourceId, filtro 0, ordem 0, false, nave)` dá a lista do painel na mesma ordem (Calandes 1, Belarion, Pyrrho, Ita 1...); com `-1` (todos os recursos) 21 pontos, com um recurso só os que o negociam (15 no Chá Doakan). São `Orb` (colônias) e `Ship` (estações de mineração de outros impérios) | confirmado |
| Preços | `StellarObject.GetFactionResourcePrice(id, isBuyPrice)` do ponto de vista do mercado: `false` = coluna COMP. (o que pagamos), `true` = coluna VEND. (o que ele nos paga). Calandes 1, Chá Doakan: 6,00 e 3,60; Belarion 10/10; Cuprica 9,00/8,99 | confirmado |
| Carga | `GetResourceAmountAvailable(id)` = coluna Carga do mercado (Calandes 1, Chá Doakan 2313; Belarion, Cuprica 0,15) | confirmado |
| Limite | `CalculateAmountWillBuy(empire, id, preço)` = coluna Limite (Calandes 1 0, Belarion 200, Cuprica 199, Pyrrho 266); o preço passado não mudou o resultado | confirmado |
| Distância (rota) | `PathFindingSystem.CalculateSystemPathTime(galaxy, empire, false, nave, ponto, nave.SummaryHyperDriveJumpRange)` = coluna Dist. do painel (Belarion 93,4M → "93M", Paxon 177,6M, Etaknan 193,2M), e a lista vem nessa ordem. Com `excludeDangerousSystems` true deu o mesmo (nenhum sistema perigoso no save) | confirmado |
| Atracar | `StellarObject.CheckCanDockAtTarget(galaxy, empire, ponto, false, true, out motivo)`: falso em Eklasoloa, Nispes 5 e Laramos 1, com o motivo já no idioma do jogo ("Temos relações hostis com o alvo") | confirmado |
| Perigo | `empire.DangerousSystems` (sistema do ponto) ou `DangerousLocations` (LocationId); nenhum ponto perigoso no save, então sem conferência | a investigar |
| Valores andam com o tempo | Carga, preços e limite mudam com o tempo de jogo (Kasotti em Dubat: carga +5,6/s, preço caindo até um piso de 4,50/2,70, limite indo a 0). Com o jogo pausado, a janela do jogo e o /api/markets batem; a página relê a cada 4 s com o modal aberto | confirmado |

## Contratos (Quest)

Levantado em 2026-12-19 pela sonda `/api/probe/contracts`, conferido contra o painel "Contratos, Comércio, Ameaças" (abas Disponíveis e Aceitos). Existem também fora do Lone Pirate.

| O quê | Como | Estado |
|---|---|---|
| Aceitos | `Empire.Quests` (1: "Entregar 130 Kasotti para Dubat", 1170 créditos, expira 2759.02.09), igual à aba Aceitos | confirmado |
| Todos | `Galaxy.Quests` (163), inclusive os aceitos por outros impérios (`AssignedEmpireId` ≥ 0) | confirmado |
| Disponíveis | Resumo do painel (136) = contratos sem dono em `Galaxy.Quests` (`AssignedEmpireId` < 0). Lista padrão (26) = sem dono + quem oferece conhecido (`QuestList.GetOffererKnown`, 30) + alvo conhecido (`ConsiderTargetKnown`), na ordem de `QuestId`: os 26 e a ordem batem com o painel | confirmado |
| Concluídos | Um contrato entregue continua em `Empire.Quests` com `CompletionDate` > 0 (Kasotti para Dubat, depois da entrega): fora dos aceitos, como no /api/quests | confirmado |
| Textos | `Quest.ResolveQuestContractDescription(galaxy, empire, q, ...)` = a linha do painel ("Entregar 130 Kasotti para Dubat por 1170 créditos") e devolve o título ("Entregar Recursos"); `ResolveRewardDescription` e `ResolvePenaltyDescription` = Recompensas e Penalidade por falha, com marcação [ULI], [GOOD], [BAD] | confirmado |
| Datas | `ExpiryDate` = "Expira em" depois de aceito (0 antes); `ExpiryYears` 5 = o prazo | confirmado |
| Lugar e alvo | `OfferIndependentColonyOrbId` = a linha de baixo do painel (Calandes 1, Pyrrho); `ResolveStellarObject` = o alvo (Orb, Ship, criatura); entregas: `ResolveTradingContractResource(galaxy, RelatedItem)` dá recurso e quantidade | confirmado |
| Entrega no mercado | O Limite de Kasotti em Dubat (130) na janela de comércio era o contrato aceito de 130 | a investigar |

## Teclado e campos de texto do jogo (lido no código, 2026-12-29; para a palette dentro do jogo)

- **Uma porta só:** `InputSystem.Update` chama `UserInterfaceController.AcceptKeyboardInput(settings, now, teclas, shift, caps, ctrl)` antes de qualquer atalho. Se devolve `true`, o jogo pula tudo: Esc e teclas especiais, atalhos do jogador (`HandleKeyPress`) e as teclas 0 a 9 (`CheckHandleHotkeys`). Um prefixo ali, com a palette aberta, basta para nenhum atalho disparar por essa via.
- **Digitando num campo do jogo** (`UserInterfaceController.ActiveTextBox`, um `DWTextBox`), a tecla só é engolida se o campo a aceita; as que ele não usa seguem para os atalhos. Setas, Enter e Esc da palette têm de ser tratadas por nós na mesma porta.
- **K é "Queue Colonize"** no mapa padrão (Shift+K cancela), e os atalhos do jogo ignoram Ctrl: Ctrl+K também dispararia a colonização. O mesmo prefixo, vendo o Ctrl+K antes, resolve. Não sobra letra livre no mapa padrão.
- **Acentos:** `KeyHelper.GetCharacterForKey` traduz a tecla para o caractere do teclado americano (`Oem1` = `;`, `OemQuotes` = `'`): sem ç nem acentos no ABNT. A busca tem de ignorar acentos.
- **Quem lê o teclado por fora:** `DistanceRulerSystem.CheckInput` só olha o Alt (régua), e `BasicCameraController` não é usado na partida. Não atrapalham.
- **Primeira versão:** `src/InGamePalette.cs`, opção `InGamePalette` (ligada por padrão desde a 0.13.0). Enter seleciona, Ctrl+Enter também leva a câmera; qual fica sendo o padrão, a decidir depois do teste no jogo.
- **Nome dos atalhos:** `KeyMapping.Description` fica vazia até o jogador abrir as configurações do jogo (`ScaledRenderer.ShowGameSettings` chama `GenerateDescriptions`). `KeyMapping.ResolveDescription(galaxy, mapping)` dá o nome na hora, no idioma do jogo.
- **Abrir uma pessoa ou facção:** `ScaledRenderer.ShowItemInUserInterface(item, DrawDetailType.Undefined, default)` com um `Character` nosso ou um `Empire` já encontrado abre a lista certa na esquerda e o painel ao lado (o que os links e mensagens do jogo usam). Confirmado no jogo em 2026-12-29.
- **Tecla segurada:** o motor só entrega o primeiro `KeyEvent` (visto no jogo em 2026-12-29); a palette repete por conta própria no desenho, com `Input.IsKeyDown`.
- **Tela de pesquisa:** aberta é `Visible` com `Minimized` falso; ao fechar, `Visible` só cai quando a opacidade chega a zero.

## Salvar, carregar e a thread do jogo (2026-12-29)

- `DWGame.Status` (`GameStatus`): 1 InitiateLoading, 2 Loading, 3 InitiateSaving, 4 Saving, 5 Generating, 6 Running, 7 Reloading, 8 PreGenerating, 9 PostLoad; 0 no menu. Salvar e carregar rodam numa `Task` própria; o `DWGame.Update` continua sendo chamado, mas o jogo só simula em Running.
- Alguns getters escrevem: `Orb.Artifacts`, `Orb.BasesAtOrb` e `Ship.Characters` trocam os ids lidos do save pelos objetos na primeira leitura, sem trava. As contas de receita e pesquisa guardam o resultado no `Empire`. `EmpireRelationList` e `SystemPathTimeList` têm trava; o `PathEngine.FactCache` é concorrente.
- Até a 0.13.0 o mod lia o jogo também durante o save e o carregamento. Desde a 0.13.1 ele para (`Snapshot.Busy`). Suspeita, **não provada**, para o crash relatado num vídeo com a 0.12.0.
- Pedidos vencidos da página ficavam na fila e rodavam todos no mesmo quadro quando o jogo voltava. Agora o vencido não roda, e cada quadro gasta cerca de 4 ms com a fila (sempre ao menos um pedido).
- `/api/perf` (`src/Perf.cs`) mede cada leitura e os quadros; `node tools/perf.mjs` roda a medição completa.
- Medido em 2026-12-29 no save de 88 MB (1.014 sistemas, 4.431 naves, 80 impérios; o nosso com 184 naves e 1 colônia): sem página 0,09 ms por segundo; com a página aberta cerca de 8 ms por segundo. Os trancos: `VictoryCondition.GenerateVictoryConditionProgresses` (cerca de 100 ms), uma vez por mês do jogo no histórico (até com a página fechada) e a cada leitura da Diplomacia.
- O jogo também faz essa conta (`Galaxy.CheckVictoryConditions`, `Empire.CalculateDifficultyFactors`): `VictoryProgress` guarda o último resultado dele e só calcula quando não há um de até 2 minutos.
- Coleta, histórico e Diplomacia são iteradores em `Spread`: cerca de 4 ms por quadro, um passo no mínimo.
- Depois da correção, no mesmo save: histórico no máximo 0,5 ms por passo e Diplomacia 2,4 ms (eram ~120 e ~125 ms de uma vez). O jogo refez a conta da vitória 5 a 8 vezes em cada fase de 15 a 25 s da medição, e o mod nenhuma.
