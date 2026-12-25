using CBHK.Domain;
using CBHK.Domain.Model;
using CBHK.View;
using CBHK.View.Generator;
using CBHK.ViewModel;
using CBHK.ViewModel.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prism.Ioc;
using System.Collections.Generic;
using System.Windows;

namespace CBHK.Utility
{
    public partial class DistributorGenerator : ObservableObject
    {
        #region Field
        private MainViewModel CBHK;
        private readonly IContainerProvider container;
        private readonly EnvironmentSettings config;
        private Dictionary<string, IRelayCommand> commandDictionary = [];
        #endregion

        #region Method
        public DistributorGenerator(IContainerProvider Container,MainView cbhk,EnvironmentSettingsService settingsService)
        {
            container = Container;
            config = settingsService.Current;
            if(cbhk.DataContext is MainViewModel mainViewModel)
            {
                CBHK = mainViewModel;
            }

            RegisterGenerators();
        }

        public IRelayCommand GetGeneratorClickCommand(string target)
        {
            if(commandDictionary.TryGetValue(target,out IRelayCommand result))
            {
                return result;
            }
            else
            {
                return null;
            }
        }

        private void RegisterGenerators()
        {
            RegisterGenerator<AdvancementView>("Advancement");
            RegisterGenerator<BannerPatternView>("BannerPattern");
            RegisterGenerator<BlockSoundSetView>("BlockSoundSet");
            RegisterGenerator<BlockTransformerView>("BlockTransformer");
            RegisterGenerator<VariantResourceView>("VariantResource");
            RegisterGenerator<OnlyOneCommandView>("Ooc");
            RegisterGenerator<DamageTypeView>("DamageType");
            RegisterGenerator<DatapackView>("Datapack");
            RegisterGenerator<ChatTypeView>("ChatType");
            RegisterGenerator<CustomWorldGeneratorView>("CustomWorld");
            RegisterGenerator<WrittenBookView>("WrittenBook");
            RegisterGenerator<SpawnerView>("Spawner");
            RegisterGenerator<RecipeView>("Recipe");
            RegisterGenerator<VillagerView>("Villager");
            RegisterGenerator<TagView>("Tag");
            RegisterGenerator<ItemView>("Item");
            RegisterGenerator<LootTableView>("LootTable");
            RegisterGenerator<PredicateView>("Predicate");
            RegisterGenerator<ItemModifierView>("ItemModifier");
            RegisterGenerator<FireworkRocketView>("Firework");
            RegisterGenerator<EntityView>("Entity");
            RegisterGenerator<SignView>("Sign");
            RegisterGenerator<DimensionView>("Dimension");
            RegisterGenerator<DimensionTypeView>("DimensionType");
            RegisterGenerator<BlockStateProviderView>("BlockStateProvider");
            RegisterGenerator<ContextFloatProviderView>("ContextFloatProvider");
            RegisterGenerator<ContextIntProviderView>("ContextIntProvider");
            RegisterGenerator<DecoratedPotPatternView>("DecoratedPotPattern");
            RegisterGenerator<DialogView>("Dialog");
            RegisterGenerator<EnchantmentView>("Enchantment");
            RegisterGenerator<EnchantmentProviderView>("EnchantmentProvider");
            RegisterGenerator<InstrumentView>("Instrument");
            RegisterGenerator<JukeboxSongView>("JukeboxSong");
            RegisterGenerator<SlotSourceView>("SlotSource");
            RegisterGenerator<SulfurCubeArchetypeView>("SulfurCubeArchetype");
            RegisterGenerator<TestEnvironmentView>("TestEnvironment");
            RegisterGenerator<TestInstanceView>("TestInstance");
            RegisterGenerator<TimelineView>("Timeline");
            RegisterGenerator<TradeSetView>("TradeSet");
            RegisterGenerator<TrialSpawnerView>("TrialSpawner");
            RegisterGenerator<TrimMaterialView>("TrimMaterial");
            RegisterGenerator<TrimPatternView>("TrimPattern");
            RegisterGenerator<VillagerTradeView>("VillagerTrade");
            RegisterGenerator<WorldClockView>("WorldClock");
            commandDictionary["Armorstand"] = new RelayCommand(ShowArmorStand);
            commandDictionary["DisplayEntitiesAnimation"] = new RelayCommand(ShowDisplayEntitiesAnimation);
        }

        private void RegisterGenerator<T>(string key) where T : Window
        {
            commandDictionary[key] = new RelayCommand(() => ShowWindow(container.Resolve<T>()));
        }

        private void ShowWindow(Window window)
        {
            SetCBHKState();
            window.Show();
            window.Focus();
        }

        private void ShowArmorStand()
        {
            ArmorStandViewModel.BeginStartupTiming();
            ArmorStandView armorStand = container.Resolve<ArmorStandView>();
            ArmorStandViewModel.MarkStartup("窗口解析与构造");
            armorStand.Show();
            ArmorStandViewModel.MarkStartup("窗口 Show");
            armorStand.Focus();
            SetCBHKState();
        }

        private void ShowDisplayEntitiesAnimation()
        {
            DisplayEntitiesAnimationView view = container.Resolve<DisplayEntitiesAnimationView>();
            ShowWindow(view);
        }

        // 旧探针与历史入口按方法名反射查找入口命令；保留只做转发的薄包装。
        private void StartAdvancementGenerator()
        {
            ShowWindow(container.Resolve<AdvancementView>());
        }
        private void StartBannerPatternGenerator()
        {
            ShowWindow(container.Resolve<BannerPatternView>());
        }
        private void StartBlockSoundSetGenerator()
        {
            ShowWindow(container.Resolve<BlockSoundSetView>());
        }
        private void StartBlockTransformerGenerator()
        {
            ShowWindow(container.Resolve<BlockTransformerView>());
        }
        private void StartArmorStandGenerator()
        {
            ShowArmorStand();
        }
        private void StartDamageTypeGenerator()
        {
            ShowWindow(container.Resolve<DamageTypeView>());
        }
        private void StartDimensionGenerator()
        {
            ShowWindow(container.Resolve<DimensionView>());
        }
        private void StartChatTpyeGenerator()
        {
            ShowWindow(container.Resolve<ChatTypeView>());
        }
        private void StartCustomWorldGeneratorGenerator()
        {
            ShowWindow(container.Resolve<CustomWorldGeneratorView>());
        }
        private void StartOnlyOneCommandGenerator()
        {
            ShowWindow(container.Resolve<OnlyOneCommandView>());
        }
        private void StartSpawnerGenerator()
        {
            ShowWindow(container.Resolve<SpawnerView>());
        }
        private void StartTagsGenerator()
        {
            ShowWindow(container.Resolve<TagView>());
        }
        private void StartItemsGenerator()
        {
            ShowWindow(container.Resolve<ItemView>());
        }
        private void StartItemModifierGenerator()
        {
            ShowWindow(container.Resolve<ItemModifierView>());
        }
        private void StartLootTableGenerator()
        {
            ShowWindow(container.Resolve<LootTableView>());
        }
        private void StartPredicateGenerator()
        {
            ShowWindow(container.Resolve<PredicateView>());
        }
        private void StartEntitiesGenerator()
        {
            ShowWindow(container.Resolve<EntityView>());
        }
        private void StartFireworksGenerator()
        {
            ShowWindow(container.Resolve<FireworkRocketView>());
        }
        private void StartRecipesGenerator()
        {
            ShowWindow(container.Resolve<RecipeView>());
        }
        private void StartVillagersGenerator()
        {
            ShowWindow(container.Resolve<VillagerView>());
        }
        private void StartWrittenBooksGenerator()
        {
            ShowWindow(container.Resolve<WrittenBookView>());
        }
        private void StartDatapacksGenerator()
        {
            ShowWindow(container.Resolve<DatapackView>());
        }
        private void StartSign()
        {
            ShowWindow(container.Resolve<SignView>());
        }
        private void StartDimensionTypeGenerator()
        {
            ShowWindow(container.Resolve<DimensionTypeView>());
        }
        private void StartBlockStateProviderGenerator()
        {
            ShowWindow(container.Resolve<BlockStateProviderView>());
        }
        private void StartVariantResourceGenerator()
        {
            ShowWindow(container.Resolve<VariantResourceView>());
        }
        private void StartContextFloatProviderGenerator()
        {
            ShowWindow(container.Resolve<ContextFloatProviderView>());
        }
        private void StartContextIntProviderGenerator()
        {
            ShowWindow(container.Resolve<ContextIntProviderView>());
        }
        private void StartDecoratedPotPatternGenerator()
        {
            ShowWindow(container.Resolve<DecoratedPotPatternView>());
        }
        private void StartDialogGenerator()
        {
            ShowWindow(container.Resolve<DialogView>());
        }
        private void StartEnchantmentGenerator()
        {
            ShowWindow(container.Resolve<EnchantmentView>());
        }
        private void StartEnchantmentProviderGenerator()
        {
            ShowWindow(container.Resolve<EnchantmentProviderView>());
        }
        private void StartInstrumentGenerator()
        {
            ShowWindow(container.Resolve<InstrumentView>());
        }
        private void StartJukeboxSongGenerator()
        {
            ShowWindow(container.Resolve<JukeboxSongView>());
        }
        private void StartSlotSourceGenerator()
        {
            ShowWindow(container.Resolve<SlotSourceView>());
        }
        private void StartSulfurCubeArchetypeGenerator()
        {
            ShowWindow(container.Resolve<SulfurCubeArchetypeView>());
        }
        private void StartTestEnvironmentGenerator()
        {
            ShowWindow(container.Resolve<TestEnvironmentView>());
        }
        private void StartTestInstanceGenerator()
        {
            ShowWindow(container.Resolve<TestInstanceView>());
        }
        private void StartTimelineGenerator()
        {
            ShowWindow(container.Resolve<TimelineView>());
        }
        private void StartTradeSetGenerator()
        {
            ShowWindow(container.Resolve<TradeSetView>());
        }
        private void StartTrialSpawnerGenerator()
        {
            ShowWindow(container.Resolve<TrialSpawnerView>());
        }
        private void StartTrimMaterialGenerator()
        {
            ShowWindow(container.Resolve<TrimMaterialView>());
        }
        private void StartTrimPatternGenerator()
        {
            ShowWindow(container.Resolve<TrimPatternView>());
        }
        private void StartVillagerTradeGenerator()
        {
            ShowWindow(container.Resolve<VillagerTradeView>());
        }
        private void StartWorldClockGenerator()
        {
            ShowWindow(container.Resolve<WorldClockView>());
        }
        private void StartDisplayEntitiesAnimation()
        {
            ShowDisplayEntitiesAnimation();
        }

        /// <summary>
        /// 设置主窗体状态
        /// </summary>
        private void SetCBHKState()
        {
            if (config.Visibility == "Collapsed")
            {
                CBHK.ShowInTaskBar = false;
            }
            CBHK.WindowState = config.Visibility switch
            {
                "Hidden" or "Collapsed" => WindowState.Minimized,
                _ => WindowState.Normal
            };
        }
        #endregion
    }
}
