using Content.Shared._RMC14.Xenonids.Hive;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Spawners;

[RegisterComponent, NetworkedComponent]
[Access(typeof(ForsakenXenoSystem))]
public sealed partial class XenoForsakenSpawnPointComponent : Component;
