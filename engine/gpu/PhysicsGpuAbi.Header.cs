namespace CuriousContraptions.Gpu;

/// <summary>
/// The 208-byte world header (Story 9.4b, Murdoch-2 R2-F4; Story 9R.5b adds the prismatic and contact-load counts). Every reader and writer of the physical world names these
/// offsets; <c>WorkshopAbiLiteralScanTests</c> fails on a literal header offset in production code.
/// </summary>
public static partial class PhysicsGpuAbi
{
    /// <summary>Zero reserved header word; the current layout is validated structurally.</summary>
    public const int HeaderReservedOffset = 0;
    public const int HeaderStatusOffset = 4;
    public const int HeaderFailureOffset = 8;
    /// <summary>Header word holding the admitted body count.</summary>
    public const int HeaderBodyCountOffset = 12;
    public const int HeaderColliderCountOffset = 16;
    public const int HeaderMaterialCountOffset = 20;
    public const int HeaderSensorCountOffset = 24;
    public const int HeaderDynamicCountOffset = 28;
    public const int HeaderEpochOffset = 32;
    public const int HeaderTickOffset = 40;
    public const int HeaderCadenceOffset = 48;
    public const int HeaderPhysicalProfileOffset = 52;
    public const int HeaderRevisionOffset = 56;
    public const int HeaderDocumentLowOffset = 64;
    public const int HeaderDocumentHighOffset = 72;
    public const int HeaderNextIdentityOffset = 80;
    /// <summary>Header word holding the committed physical-step ordinal the next tick starts from.</summary>
    public const int HeaderSourceOrdinalOffset = 88;
    /// <summary>Header word holding the residence sensors' total captured occurrences.</summary>
    public const int HeaderCapturedCountOffset = 92;
    public const int HeaderGuideCountOffset = 96;
    public const int HeaderTriggerCountOffset = 100;
    public const int HeaderContactWorkCountOffset = 104;
    /// <summary>Header word holding the prismatic joint count (Story 9R.5b; its table no longer carries an in-band header).</summary>
    public const int HeaderPrismaticCountOffset = 108;
    public const int HeaderOrientationSensorCountOffset = 112;
    public const int HeaderElectricalSourceCountOffset = 116;
    public const int HeaderElectricalBindingCountOffset = 120;
    /// <summary>Header word holding the contact-load row count (Story 9R.5b).</summary>
    public const int HeaderContactLoadCountOffset = 124;
    /// <summary>Header word holding the tensile span row count (Story 10.2b).</summary>
    public const int HeaderTensileSpanCountOffset = 128;
    /// <summary>Header word holding the revolute joint row count (Story 10.3).</summary>
    public const int HeaderRevoluteCountOffset = 132;
    /// <summary>Header word holding the compliant surface row count (Story 10.5).</summary>
    public const int HeaderCompliantSurfaceCountOffset = 136;
    /// <summary>Header word holding the mechanical transmission row count.</summary>
    public const int HeaderMechanicalTransmissionCountOffset = 140;
    /// <summary>Counts for independent finite-work capabilities.</summary>
    public const int HeaderEnergyStoreCountOffset = 144;
    public const int HeaderChamberRegionCountOffset = 148;
    public const int HeaderFiniteWorkActuatorCountOffset = 152;
    public const int HeaderCountPaddingOffset = 156;
    public const int HeaderPhysicalRevisionOffset = 160;
    public const int HeaderGasStoreCountOffset = 168;
    public const int HeaderGasShapeCountOffset = 172;
    public const int HeaderInventoryMassCountOffset = 176;
    public const int HeaderAmbientLoadCountOffset = 180;
    public const int HeaderIntegrityObserverCountOffset = 184;
    public const int HeaderAirflowSourceCountOffset = 188;
    public const int HeaderAirflowReceiverCountOffset = 192;
    public const int HeaderAirflowSampleCountOffset = 196;
    public const int HeaderAirflowExclusionCountOffset = 200;
    public const int HeaderRotaryAirflowCaptureCountOffset = 204;
    public const int HeaderCoordinateTravelCountOffset = 208;
    /// <summary>The contact-row collider list's population: integrity and touch rows' collider sets (Sensors §3).</summary>
    public const int HeaderContactRowColliderCountOffset = 212;
    /// <summary>The touch rows' population (Sensors §3, begin and end touch).</summary>
    public const int HeaderContactTouchCountOffset = 216;
    /// <summary>The passage apertures' population (ENGINE-SENSOR-VOLUMES D12–D14); the table follows the colliders.</summary>
    public const int HeaderPassageCountOffset = 220;
    /// <summary>The standing-draw rows' population (ENGINE-SUPPLY-DEMAND D5).</summary>
    public const int HeaderStandingDrawCountOffset = 224;
    /// <summary>The scene's target class count C (ENGINE-CAPABILITY-INSTANCES D13): every class mask is ⌈C ÷ 32⌉ u32 words.</summary>
    public const int HeaderTargetClassCountOffset = 228;
    /// <summary>The distinct class target sets S that class-selecting rows name by slot; the class region follows the passages.</summary>
    public const int HeaderTargetClassSetCountOffset = 232;
    /// <summary>The header's reserved zero tail starts here and runs to <see cref="HeaderBytes"/>.</summary>
    public const int HeaderPaddingOffset = 236;

    // Passage record (PassageBytes): identity U64 at 0, frame body slot U32, padding, the frame-local pose (translation and
    // rotation), then the f32 aperture radius, rearm clearance and minimum crossing speed, then padding. Fixed after admission.
    public const int PassageFrameOffset = 8;
    public const int PassageFramePaddingOffset = 12;
    public const int PassagePoseOffset = 16;
    public const int PassageRadiusOffset = 44;
    public const int PassageRearmOffset = 48;
    public const int PassageMinimumSpeedOffset = 52;
    public const int PassagePaddingOffset = 56;

    // Contact-work record (ContactWorkBytes): identity U64 at 0, owner body slot U32, target kind, the f32 target and
    // admission speeds, cooldown, named target slot, exact reservoir slot, occurrence count, then padding.
    // Its first ContactWorkDeclarationBytes never change after admission.
    public const int ContactWorkOwnerOffset = 8;
    public const int ContactWorkTargetKindOffset = 12;
    public const int ContactWorkNamedTargetOffset = 28;
    public const int ContactWorkDeclarationBytes = 36;
    public const int ContactWorkPaddingOffset = 40;
    /// <summary>The body record's motion kind U32 (static or dynamic).</summary>
    public const int BodyMotionOffset = 8;
    /// <summary>The collider record's owning body slot U32.</summary>
    public const int ColliderBodyOffset = 8;

    // Trigger record (TriggerBytes): owner body slot, target kind, f32 threshold, named target slot, then the last
    // qualified contact: count, collider, physical-step ordinal, f32 phase and f32 approach, and the touching body slot.
    public const int TriggerOwnerOffset = 8;
    public const int TriggerTargetKindOffset = 12;
    public const int TriggerThresholdOffset = 16;
    public const int TriggerThresholdPaddingOffset = 20;
    public const int TriggerNamedTargetOffset = 24;
    public const int TriggerNamedPaddingOffset = 28;
    public const int TriggerCountOffset = 32;
    public const int TriggerColliderOffset = 36;
    public const int TriggerOrdinalOffset = 40;
    public const int TriggerPhaseOffset = 44;
    public const int TriggerApproachOffset = 48;
    public const int TriggerBodyOffset = 52;
    public const int TriggerPaddingOffset = 56;

    // Every record identity is a U64 at 0. Every scalar game value is one f32 (4 bytes), every vector three consecutive f32 and every
    // rotation four (x, y, z, w); a pose is a vector then a rotation (PoseBytes). Story 9A.44: no record holds a half-precision lane.
    public const int RecordIdentityOffset = 0;
    public const int VectorBytes = 12;
    public const int RotationBytes = 16;
    /// <summary>A rotation's f32 components after its x: y, z, then w.</summary>
    public const int RotationYOffset = 4;
    public const int RotationZOffset = 8;
    public const int RotationWOffset = VectorBytes;
    public const int PoseRotationOffset = VectorBytes;
    public const int PoseBytes = VectorBytes + RotationBytes;

    // Body record (BodyBytes): motion, cell, f32 local remainder, f32 rotation and velocities, then the immutable declared lanes
    // from BodyMassOffset: mass, drag, gravity, centre of mass, principal frame and moments, four bytes of zero padding, then L5's
    // sleep lanes (ENGINE-ISLANDS-SLEEP; zero on a static body) and eight more bytes of zero padding, which fill the record. A body's
    // target classes live in the world's class region, not its record (D13).
    public const int BodyMotionPaddingOffset = 12;
    public const int BodyCellPaddingOffset = 28;
    public const int BodyLocalPaddingOffset = 44;
    public const int BodyDeclarationPaddingOffset = 148;
    /// <summary>A dynamic body's <c>BodySleepPhase</c> (u32), written by L5 only (Physics Core §5.3).</summary>
    public const int BodySleepPhaseOffset = 152;
    /// <summary>L5's sleep substeps (u32): while awake, a full rest window's while the body is quiet, else its running window's; while
    /// asleep, 0 until its delivered source load is recorded at its first substep asleep, then 1.</summary>
    public const int BodySleepSubstepsOffset = 156;
    /// <summary>The body's net L2S force (N, f32 x3) and torque about its centre of mass (N·m, f32 x3). Awake: the load of its last
    /// substep, which the next substep compares against, a change past the load-change threshold restarting its rest window. Asleep:
    /// the load of its last awake substep, which seam contract 2's load-change wake compares against.</summary>
    public const int BodySleepForceOffset = 160;
    public const int BodySleepTorqueOffset = 172;
    /// <summary>The body's running rest window (Physics Core §5.3, rest rule): the travel (m, f32 x3) and turn (rad, f32 x3) its Push
    /// velocities have made since the window began, both as they stood at its half, and its substeps (u32); zero while asleep.</summary>
    public const int BodySleepTravelOffset = 184;
    public const int BodySleepTurnOffset = 196;
    public const int BodySleepHalfTravelOffset = 208;
    public const int BodySleepHalfTurnOffset = 220;
    public const int BodySleepWindowOffset = 232;
    /// <summary>The substeps of a full rest window, 0.5 s. A running one has fewer.</summary>
    public const uint BodyRestWindowSubsteps = WorkshopCadenceSettings.PhysicalFrequency / 2;
    /// <summary>The number of continuous-source deliveries (airflow branches) that loaded the body in its last substep (u32), which the
    /// next substep compares against: a source starting or stopping on an awake body restarts its rest window, and on a sleeping one
    /// wakes it (seam contract 2, the delivered load).</summary>
    public const int BodySleepDeliveriesOffset = 236;
    /// <summary>Two f32 magnitude lanes, zero while awake. Asleep: the magnitudes of the source impulse (N·s) and moment (N·m·s)
    /// delivered to it at its first substep asleep, which every later substep asleep compares against with no threshold (its pose and
    /// velocity are frozen, so an unchanged source delivers the same bits).</summary>
    public const int BodySleepDeliveredImpulseOffset = 240;
    public const int BodySleepDeliveredMomentOffset = 244;
    /// <summary>The body record's zero tail padding, from here to the record's end.</summary>
    public const int BodySleepPaddingOffset = 248;

    // Collider record (ColliderBytes): owning body slot, material slot, shape, f32 pose, radius and half-extents.
    public const int ColliderMaterialOffset = 12;
    public const int ColliderShapeOffset = 16;
    public const int ColliderContactLoadOffset = 20;
    public const int ColliderPoseOffset = 24;
    public const int ColliderRadiusOffset = 52;
    public const int ColliderHalfExtentsOffset = 56;
    public const int ColliderExtrusionJointOffset = 68;
    public const int ColliderExtrusionCutOffset = 72;
    public const int ColliderExtrusionDistalOffset = 76;
    public const int ColliderParticipationOffset = 80;
    /// <summary>The collider's f32 stress concentration (Sensors §3, integrity measure): finite and at least 1.</summary>
    public const int ColliderStressConcentrationOffset = 84;
    public const int ColliderPaddingOffset = 88;

    // Material record (MaterialBytes): f32 restitution, bounce threshold, friction and rolling resistance.
    public const int MaterialRestitutionOffset = 8;
    public const int MaterialBounceThresholdOffset = 12;
    public const int MaterialFrictionOffset = 16;
    public const int MaterialRollingResistanceOffset = 20;
    public const int MaterialPaddingOffset = 24;

    // Residence sensor record (SensorBytes): the immutable declaration (frame slot, target argument, participation, f32 pose, bounds,
    // speed limit, dwell, target kind and occupancy rule), then zero padding. The pair state is committed interaction state. A row's
    // target argument is its named body slot when its kind names one, its class set slot when its kind selects by class, and
    // NoBody otherwise; the guide, trigger, contact-work, chamber and touch rows share the rule.
    public const int SensorFrameOffset = 8;
    public const int SensorTargetOffset = 12;
    public const int SensorParticipationOffset = 16;
    public const int SensorParticipationPaddingOffset = 20;
    public const int SensorPoseOffset = 24;
    public const int SensorMinimumOffset = 52;
    public const int SensorMaximumOffset = 64;
    public const int SensorSpeedLimitOffset = 76;
    public const int SensorDwellOffset = 80;
    public const int SensorTargetKindOffset = 84;
    public const int SensorOccupancyOffset = 88;
    public const int SensorPaddingOffset = 92;

    // Planar guide record (GuideBytes): frame and target slots, f32 pose, bounds, maximum acceleration, support height and margin.
    public const int GuideFrameOffset = 8;
    public const int GuideTargetOffset = 12;
    public const int GuidePoseOffset = 16;
    public const int GuideMinimumOffset = 44;
    public const int GuideMaximumOffset = 56;
    public const int GuideMaximumAccelerationOffset = 68;
    public const int GuideSupportHeightOffset = 72;
    public const int GuideSupportMarginOffset = 76;
    public const int GuideTargetKindOffset = 80;
    public const int GuidePaddingOffset = 84;

    // Orientation sensor record (OrientationSensorBytes): the immutable declaration (body slot, initial rotation and the f32
    // cosine of the half threshold angle) in its first OrientationSensorDeclarationBytes, then the sticky fired state.
    public const int OrientationSensorBodyOffset = 8;
    public const int OrientationSensorBodyPaddingOffset = 12;
    public const int OrientationSensorCosineOffset = 32;
    public const int OrientationSensorCosinePaddingOffset = 36;
    public const int OrientationSensorDeclarationBytes = 40;
    public const int OrientationSensorPhaseOffset = 40;
    public const int OrientationSensorOrdinalOffset = 44;
    public const int OrientationSensorEventPhaseOffset = 48;
    public const int OrientationSensorPaddingOffset = 52;
}
