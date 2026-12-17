using System;
using System.Linq;

namespace CBHK.Probe
{
    /// <summary>
    /// mcdoc 渲染管线的判据探针（门禁落点）：
    /// 退出码 0 = 全绿，1 = 有红，2 = 环境不足（不许当成 SKIP 混过去）。
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // --check-trace 带一个路径参数，单独分派（其它命令是"两段式"，如 --gate sync）
            if (args.Length >= 1 && args[0] == "--check-trace")
            {
                return Gates.CheckTrace(args.Length >= 2
                    ? args[1]
                    : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mcdoc-trace.log"));
            }
            if (args.Length >= 2 && args[0] == "--perf" && args[1] == "item")
            {
                return Perf.Item();
            }
            if (args.Length >= 1 && args[0] == "--uv-axis")
            {
                return UvAxis.Run(args.Length >= 2 ? args[1] : null,
                    args.Length >= 3 ? args[2] : null);
            }
            if (args.Length >= 1 && args[0] == "--render-armor")
            {
                return ArmorRender.Run(args.Length >= 2 ? args[1] : null,
                    args.Length >= 3 ? args[2] : "full",
                    args.Length >= 4 ? int.Parse(args[3]) : 520);
            }
            if (args.Length >= 1 && args[0] == "--export-stage")
            {
                return StageExport.Run(args.Length >= 2 ? args[1] : null);
            }
            if (args.Length >= 1 && args[0] == "--render")
            {
                return Render.Rows(args.Length >= 2 ? args[1] : null);
            }
            if (args.Length >= 1 && args[0] == "--render-dimension")
            {
                return Render.Dimension(args.Length >= 2 ? args[1] : null);
            }
            if (args.Length >= 1 && args[0] == "--render-advancement")
            {
                return Render.Advancement(args.Length >= 2 ? args[1] : null);
            }
            if (args.Length >= 1 && args[0] == "--render-window")
            {
                return WindowPerf.Open(args.Length >= 2 ? args[1] : null);
            }
            if (args.Length >= 1 && args[0] == "--render-variant")
            {
                return WindowPerf.RenderVariant(args.Length >= 2 ? args[1] : null, args.Length >= 3 ? args[2] : null);
            }
            if (args.Length >= 1 && args[0] == "--virtualization")
            {
                return WindowPerf.Virtualization(args.Length >= 2 ? args[1] : ".probe-tmp\\virtualization");
            }
            var mode = args.Length >= 2 ? args[0] + " " + args[1] : "";
            try
            {
                return mode switch
                {
                    "--gate sync" => Gates.Sync(),
                    "--gate parse" => Gates.Parse(),
                    "--gate caret" => Gates.Caret(),
                    "--case criterion-empty" => Gates.CriterionEmpty(args.Contains("--with-lsp")),
                    "--case unknown-field" => Gates.UnknownField(),
                    "--case duplicate-item-projection" => Gates.DuplicateItemProjection(),
                    "--case number-edit-row-stable" => Gates.NumberEditRowStable(),
                    "--case number-range-warning" => Gates.NumberRangeWarning(),
                    "--case optional-bool-unset" => Gates.OptionalBoolUnset(),
                    "--case mcdoc-open-tree-public" => Gates.McdocOpenTreePublic(),
                    "--case generator-entry-pages" => Gates.GeneratorEntryPages(),
                "--case generator-view-load" => Gates.GeneratorViewLoad(),
                "--case variant-resource" => Gates.VariantResource(),
                "--case armor-stand-writer" => Gates.ArmorStandWriter(),
                "--case armor-stand-fixture" => Gates.ArmorStandFixture(),
                "--case geo-model-parse" => Gates.GeoModelParse(),
                "--case geo-model-mesh" => Gates.GeoModelMesh(),
                "--case armor-stand-binding" => Gates.ArmorStandBinding(),
                "--case armor-stand-undo" => Gates.ArmorStandUndo(),
                "--case armor-stand-edit" => Gates.ArmorStandEditGate(),
                "--case model-viewport" => Gates.ModelViewportGate(),
                "--case mcdoc-corpus" => Gates.McdocCorpusGate(),
                "--case armor-stand-nbt" => Gates.ArmorStandNbtGate(),
                "--case registry-data" => Gates.RegistryDataGate(),
                "--case imageset-path" => Gates.ImageSetPathGate(),
                "--case firework-command" => Gates.FireworkCommandGate(),
                "--case firework-radial-field" => Gates.FireworkRadialFieldGate(),
                "--case firework-creeper-radial-field" => Gates.FireworkCreeperRadialFieldGate(),
                "--case firework-burst-radial-field" => Gates.FireworkBurstRadialFieldGate(),
                "--case number-control" => Gates.NumberControlGate(),
                "--case refactor" => Gates.RefactorGate(),
                "--case armor-stand-equipment" => Gates.ArmorStandEquipmentGate(),
                "--case armor-stand-equipment-render" => Gates.ArmorStandEquipmentRenderGate(),
                    "--case entity-startup-smoke" => Gates.EntityStartupSmoke(),
                    "--case list-drag-swap" => Gates.ListDragSwap(),
                    "--case real-predicate-condition-switch" => Gates.RealPredicateConditionSwitch(),
                    "--case dimension-light-field-types" => Gates.DimensionLightFieldTypes(),
                    "--case union-list-item-actions" => Gates.UnionListItemActions(),
                    "--case legacy-delete-live" => Gates.LegacyDeleteLive(),
                    "--case sequential-edit" => Gates.SequentialEdit(),
                    "--case rebuild-semantics" => Gates.RebuildSemantics(),
                    "--case legacy-delete" => Gates.LegacyDelete(),
                    "--case legacy-delete-top" => Gates.LegacyDeleteTop(),
                    "--case clear-unknown-fields" => Gates.ClearUnknownFields(),
                    "--case version-roundtrip" => Gates.VersionRoundtrip(),
                    "--case no-selfstart" => Gates.NoSelfStart(),

                    "--case projector-idle" => Gates.ProjectorIdle(),
                    "--case diagnostics-refresh" => Gates.DiagnosticsRefresh(),
                    "--case registry-id-namespace" => Gates.RegistryIdNamespace(),
                    "--case union-branch-stale" => Gates.UnionBranchStale(),
                    "--case blockstate-enum-first-build" => Gates.BlockStateEnumFirstBuild(),
                    "--case blockstate-enum-after-value" => Gates.BlockStateEnumAfterValue(),
                    "--case dependents-declaration-shape" => Gates.DependentsDeclarationShape(),
                    "--case text-edit-reevaluates-dependents" => Gates.TextEditReevaluatesDependents(),
                    "--case value-gate-scope" => Gates.ValueGateScope(),
                    "--case union-switch-shape" => Gates.UnionSwitchShape(),
                    "--case required-candidate-not-blank" => Gates.RequiredCandidateNotBlank(),
                    "--case optional-defaults-stay-out" => Gates.OptionalDefaultsStayOutOfJson(),
                    "--case optional-union-no-detached-branch" => Gates.OptionalUnionNoDetachedBranch(),
                    "--case real-advancement-conditions-attached" => Gates.RealAdvancementConditionsAttached(),
                    "--case player-resolve-dump" => Gates.PlayerResolveDump(),
                    "--case player-branch-add" => Gates.PlayerBranchAdd(),
                "--case illegal-shape-diag" => Gates.IllegalShapeDiag(),
            "--case dimension-shape" => Gates.DimensionShape(),
            "--case enum-mismatch-candidates" => Gates.EnumMismatchCandidates(),
            "--case enum-key-select" => Gates.EnumKeySelect(),
            "--case entry-key-label-and-unset" => Gates.EntryKeyLabelAndUnset(),
            "--case order-and-required-badge" => Gates.OrderAndRequiredBadge(),
            "--case components-add-entry" => Gates.ComponentsAddEntry(),
            "--case id-field-degrade" => Gates.IdFieldDegrade(),
            "--case id-space-sources" => Gates.IdSpaceSources(),
            "--case id-path-folder" => Gates.IdPathFolder(),
            "--case entry-version-range" => Gates.EntryVersionRange(),
            "--case recursive-union-nesting" => Gates.RecursiveUnionNesting(),
            "--case list-add-buttons" => Gates.ListAddButtons(),
                    "--case map-entry-list-add" => Gates.MapEntryListAdd(),
                    "--case key-rename-duplicate" => Gates.KeyRenameDuplicate(),
                    "--case mismatch-heal-paths" => Gates.MismatchHealPaths(),
                    "--case key-cell-candidates-only" => Gates.KeyCellCandidatesOnly(),
                    "--case row-overflow-menu" => Gates.RowOverflowMenu(),
                    "--case blockstate-conditions-state" => Gates.BlockStateConditionsState(),
            "--case id-value-outside-candidates" => Gates.IdValueOutsideCandidates(),
            "--case union-no-branch" => Gates.UnionNoBranch(),
            "--case union-branch-toggle" => Gates.UnionBranchToggle(),
            "--case bool-unset-branch" => Gates.BoolUnsetBranch(),
            "--case notify-storm" => Gates.NotifyStorm(),
            "--case ls-document" => Gates.LsDocument(),
                    "--case union-unset-recursion" => Gates.UnionUnsetRecursion(),
                    "--case key-select-after-add" => Gates.KeySelectAfterAdd(),
                    "--case optional-bool-row" => Gates.OptionalBoolRow(),
            "--case optional-enum-row" => Gates.OptionalEnumRow(),
            "--case version-follows-runtime" => Gates.VersionFollowsRuntime(),
            "--case worldgen-entry-document" => Gates.WorldgenEntryDocument(),
            "--case dimension-template" => Gates.DimensionTemplate(),
            "--case all-templates" => Gates.AllTemplates(),
            "--case length-bounds" => Gates.LengthBounds(),
                "--case enter-block-dump" => Gates.EnterBlockDump(),
            "--case player-value-resolve" => Gates.PlayerValueResolve(),
                    "--case error-sink-selftest" => Gates.ErrorSinkSelfTest(),
                    "--case delete-field-clears-children" => Gates.DeleteFieldClearsChildren(),
                    "--case real-advancement-conditions-derived-state" => Gates.RealAdvancementConditionsDerivedState(),
                    "--case optional-id-field-defaults-to-unset" => Gates.OptionalIdFieldDefaultsToUnset(),
                    "--case optional-id-unset-survives-reprojection" => Gates.OptionalIdUnsetSurvivesReprojection(),
                    "--case benign-skip-no-badge" => Gates.BenignSkipNoBadge(),
                    "--case structure-change-reevaluates" => Gates.StructureChangeReevaluates(),
                    "--case rebuild-entry-identity" => Gates.RebuildEntryIdentity(),
                    "--case union-display-materializes" => Gates.UnionDisplayMaterializes(),
                    "--case tag-required-candidates" => Gates.TagRequiredCandidates(),
                    "--case real-dimension-default-branch" => Gates.RealDimensionDefaultBranch(),
                    "--case default-tag-value" => Gates.DefaultTagValue(),
                    "--case switch-clears-old-members" => Gates.SwitchClearsOldMembers(),
                    "--case list-item-remove-self" => Gates.ListItemRemoveSelf(),
                    "--case real-dimension-dependent-clear" => Gates.RealDimensionDependentClear(),
                    "--case attributes-entry-union" => Gates.AttributesEntryUnion(),
                    "--case attributes-modifier-branch" => Gates.AttributesModifierBranch(),
                    "--case solve-algebra" => Gates.SolveAlgebra(),
                    "--case optional-struct-add" => Gates.OptionalStructAdd(),
                    "--case tuple-item-actions" => Gates.TupleItemActions(),
                    "--case leftover-key-deletable" => Gates.LeftoverKeyDeletable(),
                    "--case music-volume-entry" => Gates.MusicVolumeEntry(),
                    "--case required-shell-expand" => Gates.RequiredShellExpand(),
                    "--case loot-table-array-root" => Gates.LootTableArrayRoot(),
                    "--case entry-document-shape" => Gates.EntryDocumentShape(),
                    "--case list-item-commands" => Gates.ListItemCommands(),
                    "--case root-union-branch" => Gates.RootUnionBranch(),
                    "--case editor-channel-writes" => Gates.EditorChannelWrites(),
                    "--case parse-scan" => Gates.ParseScan(),
                    "--case registries-bundle" => Gates.RegistriesBundle(),
                "--case blockstate-bundle" => Gates.BlockStateBundle(),
            "--case loot-table-functions-move" => Gates.LootTableFunctionsMove(),
                    "--case block-properties-resolve" => Gates.BlockPropertiesResolve(),
 "--case unset-keeps-parent-shape" => Gates.UnsetKeepsParentShape(),
                    "--case blockstate-properties" => Gates.BlockstateProperties(),
                    "--case entry-child-switch" => Gates.EntryChildSwitch(),
                    "--case union-unresolved" => Gates.UnionUnresolved(),
                    "--case union-stable" => Gates.UnionStable(),
                    "--case union-identity" => Gates.UnionIdentity(),
                    "--case required-enum" => Gates.RequiredEnum(),
                    "--case memory" => Gates.Memory(),
                    "--case condition-dispatch-load" => Gates.ConditionDispatchOnLoad(),
                    "--case condition-switch-keeps-value" => Gates.ConditionSwitchKeepsValue(),
                    "--case generic-dispatcher-spread" => Gates.GenericDispatcherSpread(),
                    "--case real-dimension-light-level" => Gates.RealDimensionLightLevel(),
                    "--case real-dimension-default" => Gates.RealDimensionDefault(),
                    "--case vm-union-switch" => Gates.VmUnionSwitch(),
                    "--case generic-arg-dynamic-index" => Gates.GenericArgDynamicIndex(),
                    "--case discriminator-empty-string" => Gates.DiscriminatorEmptyString(),
                    "--case list-item-row-state" => Gates.ListItemRowState(),
                    "--case loot-entry-load" => Gates.LootEntryLoad(),
                    "--case vm-loot-add-entry" => Gates.VmLootAddEntry(),
                    "--case vm-loot-entry-actions" => Gates.VmLootEntryActions(),
                    "--case vm-loot-entry-enum-switch" => Gates.VmLootEntryEnumSwitch(),
                    "--case vm-loot-root-type-field" => Gates.VmLootRootTypeField(),
                    "--case union-list-branch-actions" => Gates.UnionListBranchActions(),
                    "--case vm-item-modifier-list-move" => Gates.VmItemModifierListMove(),
                    "--case vm-item-modifier-list-remove" => Gates.VmItemModifierListRemove(),
                    "--case vm-item-modifier-object-enum-switch" => Gates.VmItemModifierObjectEnumSwitch(),
                    "--case vm-item-modifier-single-entry-remove" => Gates.VmItemModifierSingleEntryRemove(),
                    "--case vm-item-modifier-list-to-object" => Gates.VmItemModifierListToObject(),
                    "--case loot-blockstate-properties" => Gates.LootBlockstateProperties(),
                    "--case item-modifier-blockstate-expanded" => Gates.ItemModifierBlockstateExpanded(),
                    "--case blockstate-properties-add-after-switch" => Gates.BlockStatePropertiesAddAfterSwitch(),
                    "--case text-invisible-whitespace" => Gates.TextInvisibleWhitespace(),
                    "--case map-entry-has-no-list-item-commands" => Gates.MapEntryHasNoListItemCommands(),
                    "--case perf-stages" => Gates.PerfStages(),
                    "--case perf-dimension-open" => Gates.PerfDimensionOpen(),
                    "--case sync-typing" => Gates.SyncTyping(),
                    "--case sync-indent" => Gates.SyncIndent(),
                    "--case sync-fallback-reasons" => Gates.SyncFallbackReasons(),
            "--case sync-tail-insert" => Gates.SyncTailInsert(),
            "--case sync-tail-delete" => Gates.SyncTailDelete(),
            "--case sync-member-add" => Gates.SyncMemberAdd(),
            "--case sync-member-delete" => Gates.SyncMemberDelete(),
            "--case text-item-splice" => Gates.TextItemSplice(),
            "--case big-structure" => Gates.BigStructure(),
            "--case build-profile" => Gates.BuildProfile(),
                    "--case number-step-quiet" => Gates.NumberStepQuiet(),
                    "--case item-custom-tag-entry" => Gates.ItemCustomTagEntry(),
                    "--case external-command-parser" => Gates.ExternalCommandParser(),
                    "--case resource-dispatcher-keys" => Gates.ResourceDispatcherKeys(),
                    "--case union-scalar-branch-buttons" => Gates.UnionScalarBranchButtons(),
                    "--case required-error-refresh" => Gates.RequiredErrorRefresh(),
                    "--case number-live-typing" => Gates.NumberLiveTyping(),
                    "--case rename-pencil-key-select" => Gates.RenamePencilKeySelect(),
                    "--case searchbox-home" => SearchBoxHome.Run(args.Length >= 3 ? args[2] : null),
                    _ => Usage()
                };
            }
            catch (Exception error)
            {
                Console.WriteLine("[红] 探针异常：" + error);
                return 1;
            }
        }

        private static int Usage()
        {
            Console.WriteLine("用法：CBHK.Probe --gate sync | --gate parse | --gate caret | --case criterion-empty [--with-lsp] | --case unknown-field | --check-trace <日志路径>");
            return 2;
        }
    }
}
