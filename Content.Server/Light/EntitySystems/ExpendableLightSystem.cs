using Content.Server.Stack;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.Light;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.IgnitionSource;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Toggleable;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using JetBrains.Annotations;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Light.EntitySystems
{
    [UsedImplicitly]
    public sealed class ExpendableLightSystem : SharedExpendableLightSystem
    {
        [Dependency] private readonly SharedItemSystem _item = default!;
        [Dependency] private readonly ClothingSystem _clothing = default!;
        [Dependency] private readonly TagSystem _tagSystem = default!;
        [Dependency] private readonly SharedAudioSystem _audio = default!;
        [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
        [Dependency] private readonly StackSystem _stackSystem = default!;
        [Dependency] private readonly NameModifierSystem _nameModifier = default!;

        // RMC14
        [Dependency] private readonly SharedPhysicsSystem _physics = default!;
        [Dependency] private readonly RMCExpendableLightSystem _rmcExpendableLight = default!;

        private static readonly ProtoId<TagPrototype> TrashTag = "Trash";

        public override void Initialize()
        {
            base.Initialize();

            // RMC14
            SubscribeLocalEvent<ExpendableLightComponent, MapInitEvent>(OnExpLightInit);
            // RMC14

            SubscribeLocalEvent<ExpendableLightComponent, UseInHandEvent>(OnExpLightUse);
            SubscribeLocalEvent<ExpendableLightComponent, GetVerbsEvent<ActivationVerb>>(AddIgniteVerb);
            SubscribeLocalEvent<ExpendableLightComponent, InteractUsingEvent>(OnInteractUsing);
            SubscribeLocalEvent<ExpendableLightComponent, RefreshNameModifiersEvent>(OnRefreshNameModifiers);
        }

        public override void Update(float frameTime)
        {
            var query = EntityQueryEnumerator<RMCActiveExpendableLightComponent, ExpendableLightComponent>();
            while (query.MoveNext(out var uid, out _, out var light))
            {
                UpdateLight((uid, light), frameTime);
            }
        }

        private void UpdateLight(Entity<ExpendableLightComponent> ent, float frameTime)
        {
            var component = ent.Comp;
            if (!component.Activated)
                return;

            component.StateExpiryTime -= frameTime;

            // RMC14
            Dirty(ent);

            if (component.StateExpiryTime <= 0f)
            {
                switch (component.CurrentState)
                {
                    case ExpendableLightState.Lit:
                        component.CurrentState = ExpendableLightState.PhaseOne; //RMC14
                        _rmcExpendableLight.OnChange(ent); // RMC14
                        component.StateExpiryTime = (float)component.PhaseOneDuration.TotalSeconds; // RMC14

                        if (component.PhaseOneDuration.TotalSeconds != 0f)
                            UpdateVisualizer(ent);

                        break;

                    //RMC14
                    case ExpendableLightState.PhaseOne:
                        component.CurrentState = ExpendableLightState.PhaseTwo;
                        _rmcExpendableLight.OnChange(ent); // RMC14
                        component.StateExpiryTime = (float)component.PhaseTwoDuration.TotalSeconds;

                        if (component.PhaseTwoDuration.TotalSeconds != 0f)
                            UpdateVisualizer(ent);

                        break;
                    //RMC14
                    case ExpendableLightState.PhaseTwo:
                        component.CurrentState = ExpendableLightState.PhaseThree;
                        _rmcExpendableLight.OnChange(ent); // RMC14
                        component.StateExpiryTime = (float)component.PhaseThreeDuration.TotalSeconds;

                        if (component.PhaseThreeDuration.TotalSeconds != 0f)
                            UpdateVisualizer(ent);
                        break;
                    //RMC14
                    case ExpendableLightState.PhaseThree:
                        component.CurrentState = ExpendableLightState.PhaseFour;
                        _rmcExpendableLight.OnChange(ent); // RMC14
                        component.StateExpiryTime = (float)component.PhaseFourDuration.TotalSeconds;

                        if (component.PhaseFourDuration.TotalSeconds != 0f)
                            UpdateVisualizer(ent);
                        break;
                    //RMC14
                    case ExpendableLightState.PhaseFour:
                        component.CurrentState = ExpendableLightState.PhaseFive;
                        _rmcExpendableLight.OnChange(ent); // RMC14
                        component.StateExpiryTime = (float)component.PhaseFiveDuration.TotalSeconds;

                        if (component.PhaseFiveDuration.TotalSeconds != 0f)
                            UpdateVisualizer(ent);
                        break;

                    //RMC14
                    case ExpendableLightState.PhaseFive:
                        component.CurrentState = ExpendableLightState.Fading;
                        _rmcExpendableLight.OnChange(ent); // RMC14
                        component.StateExpiryTime = (float)component.FadeOutDuration.TotalSeconds;

                        UpdateVisualizer(ent);
                        break;

                    default:
                    case ExpendableLightState.Fading:
                        component.CurrentState = ExpendableLightState.Dead;
                        _rmcExpendableLight.OnChange(ent); // RMC14
                        _nameModifier.RefreshNameModifiers(ent.Owner);

                        _tagSystem.AddTag(ent, TrashTag);

                        UpdateSounds(ent);
                        UpdateVisualizer(ent);

                        if (TryComp<ItemComponent>(ent, out var item))
                        {
                            // RMC14
                            _item.SetHeldPrefix(ent, component.HeldPrefixUnlit, component: item);
                            _appearance.SetData(ent, ToggleableVisuals.Enabled, false);
                        }

                        // RMC14
                        if (HasComp<PhysicsComponent>(ent))
                            _physics.SetBodyType(ent, BodyType.Dynamic);

                        break;
                }
            }
        }

        /// <summary>
        ///     Enables the light if it is not active. Once active it cannot be turned off.
        /// </summary>
        public bool TryActivate(Entity<ExpendableLightComponent> ent)
        {
            // RMC14
            if (HasComp<FlareSignalComponent>(ent) &&
                HasComp<DropshipTargetComponent>(ent))
            {
                return false;
            }

            var component = ent.Comp;
            if (!component.Activated && component.CurrentState == ExpendableLightState.BrandNew)
            {
                if (TryComp<ItemComponent>(ent, out var item))
                {
                    // RMC14
                    _item.SetHeldPrefix(ent, component.HeldPrefixLit, component: item);
                    _appearance.SetData(ent, ToggleableVisuals.Enabled, true);
                }

                var ignite = new IgnitionEvent(true);
                RaiseLocalEvent(ent, ref ignite);

                component.CurrentState = ExpendableLightState.Lit;
                _rmcExpendableLight.OnChange(ent);

                // RMC14
                Dirty(ent);

                UpdateSounds(ent);
                UpdateVisualizer(ent);
            }
            return true;
        }

        private void OnInteractUsing(EntityUid uid, ExpendableLightComponent component, ref InteractUsingEvent args)
        {
            if (args.Handled)
                return;

            if (!TryComp(args.Used, out StackComponent? stack))
                return;

            if (stack.StackTypeId != component.RefuelMaterialID)
                return;

            if (component.StateExpiryTime + component.RefuelMaterialTime.TotalSeconds >= component.RefuelMaximumDuration.TotalSeconds)
                return;

            if (component.CurrentState is ExpendableLightState.Dead)
            {
                component.CurrentState = ExpendableLightState.BrandNew;
                _rmcExpendableLight.OnChange((uid, component)); // RMC14

                component.StateExpiryTime = (float)component.RefuelMaterialTime.TotalSeconds;

                _nameModifier.RefreshNameModifiers(uid);
                _stackSystem.SetCount(args.Used, stack.Count - 1, stack);
                UpdateVisualizer((uid, component));
                return;
            }

            component.StateExpiryTime += (float)component.RefuelMaterialTime.TotalSeconds;
            _stackSystem.SetCount(args.Used, stack.Count - 1, stack);
            args.Handled = true;
        }

        private void OnRefreshNameModifiers(Entity<ExpendableLightComponent> entity, ref RefreshNameModifiersEvent args)
        {
            if (entity.Comp.CurrentState is ExpendableLightState.Dead)
                args.AddModifier("expendable-light-spent-prefix");
        }

        private void UpdateVisualizer(Entity<ExpendableLightComponent> ent, AppearanceComponent? appearance = null)
        {
            var component = ent.Comp;
            if (!Resolve(ent, ref appearance, false))
                return;

            _appearance.SetData(ent, ExpendableLightVisuals.State, component.CurrentState, appearance);

            switch (component.CurrentState)
            {
                case ExpendableLightState.Lit:
                    _appearance.SetData(ent, ExpendableLightVisuals.Behavior, component.TurnOnBehaviourID, appearance);
                    break;

                //RMC14
                case ExpendableLightState.PhaseOne:
                    _appearance.SetData(ent, ExpendableLightVisuals.Behavior, component.PhaseOneBehaviourID, appearance);
                    break;
                //RMC14
                case ExpendableLightState.PhaseTwo:
                    _appearance.SetData(ent, ExpendableLightVisuals.Behavior, component.PhaseTwoBehaviourID, appearance);
                    break;
                //RMC14
                case ExpendableLightState.PhaseThree:
                    _appearance.SetData(ent, ExpendableLightVisuals.Behavior, component.PhaseThreeBehaviourID, appearance);
                    break;
                //RMC14
                case ExpendableLightState.PhaseFour:
                    _appearance.SetData(ent, ExpendableLightVisuals.Behavior, component.PhaseFourBehaviourID, appearance);
                    break;
                //rMC14
                case ExpendableLightState.PhaseFive:
                    _appearance.SetData(ent, ExpendableLightVisuals.Behavior, component.PhaseFiveBehaviourID, appearance);
                    break;

                case ExpendableLightState.Fading:
                    _appearance.SetData(ent, ExpendableLightVisuals.Behavior, component.FadeOutBehaviourID, appearance);
                    break;

                case ExpendableLightState.Dead:
                    _appearance.SetData(ent, ExpendableLightVisuals.Behavior, string.Empty, appearance);
                    // RMC14
                    if (TryComp<CartridgeAmmoComponent>(ent, out var cartridge))
                    {
                        cartridge.Spent = true;
                        Dirty(ent,cartridge);
                    }
                    // RMC14
                    var ignite = new IgnitionEvent(false);
                    RaiseLocalEvent(ent, ref ignite);
                    break;
            }
        }

        private void UpdateSounds(Entity<ExpendableLightComponent> ent)
        {
            var component = ent.Comp;

            switch (component.CurrentState)
            {
                case ExpendableLightState.Lit:
                    _audio.PlayPvs(component.LitSound, ent);
                    break;
                case ExpendableLightState.Fading:
                    break;
                default:
                    _audio.PlayPvs(component.DieSound, ent);
                    break;
            }

            if (TryComp<ClothingComponent>(ent, out var clothing))
            {
                _clothing.SetEquippedPrefix(ent, component.Activated ? "Activated" : string.Empty, clothing);
            }
        }

        // RMC14
        private void OnExpLightInit(EntityUid uid, ExpendableLightComponent component, MapInitEvent args)
        {
            if (TryComp<ItemComponent>(uid, out var item))
            {
                // RMC14
                _item.SetHeldPrefix(uid, component.HeldPrefixUnlit, component: item);
                _appearance.SetData(uid, ToggleableVisuals.Enabled, false);
            }

            component.CurrentState = ExpendableLightState.BrandNew;
            _rmcExpendableLight.OnChange((uid, component)); // RMC14
            component.StateExpiryTime = (float)component.GlowDuration.TotalSeconds;

			// RMC14
            if (component.StartsActivated)
                TryActivate((uid, component));

            // RMC14
            Dirty(uid, component);

            EnsureComp<PointLightComponent>(uid);
        }
        // RMC14

        private void OnExpLightUse(Entity<ExpendableLightComponent> ent, ref UseInHandEvent args)
        {
            if (args.Handled)
                return;

            if (TryActivate(ent))
                args.Handled = true;
        }

        private void AddIgniteVerb(Entity<ExpendableLightComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
        {
            if (!args.CanAccess || !args.CanInteract || HasComp<XenoComponent>(args.User))
                return;

            if (ent.Comp.CurrentState != ExpendableLightState.BrandNew)
                return;

            // Ignite the flare or make the glowstick glow.
            // Also hot damn, those are some shitty glowsticks, we need to get a refund.
            ActivationVerb verb = new()
            {
                Text = Loc.GetString("expendable-light-start-verb"),
                Icon = new SpriteSpecifier.Texture(new ("/Textures/Interface/VerbIcons/light.svg.192dpi.png")),
                Act = () => TryActivate(ent)
            };
            args.Verbs.Add(verb);
        }
    }
}
