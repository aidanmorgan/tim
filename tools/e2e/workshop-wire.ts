// Hand-written helpers over the FlatBuffers wire accessors: the authored-state dump and the mock response encoder.
// The accessors themselves are build output: CuriousContraptions.Abstractions generates them from schemas/workshop_wire.fbs into the
// ignored tools/e2e/.wire/ (see schemas/README.md). Import a generated name from './.wire/curious-contraptions/wire.ts', never
// from this module, which declares and re-exports none.
import * as flatbuffers from 'flatbuffers';
import { ActivationMemoryRecordT, BodyReadT, BodySleepPhase, CaptureLatchReadT, ContactWorkStoreRecordT, ElectricalEnable, ElectricalSourceRecordT, EnergyStoreReadRecordT, PhysicalCommitRevisionRecordT, Quat4fT, Vec3fT, Vec3iT, SavedConstruction, WireRootIdentifier, WorkshopResponse } from './.wire/curious-contraptions/wire.ts';
import type { BodyRead, CaptureLatchRead, ConnectionRecord, ConstructionRecord, ConstructionRecordT, ContactWorkStoreRecord, ElectricalSourceRecord, EnergyStoreReadRecord, InstanceRecord, PortRole, PuzzleRecord, SavedConstructionT, WorkshopConnectionDomain, WorkshopResponseT } from './.wire/curious-contraptions/wire.ts';
import { PortRoleNames, PortRoleValues, WorkshopConnectionDomainNames } from './.enums/schema-tables.ts';
import { fieldIn, listIn, readJson, textIn } from './json-fields.ts';
import { present } from '../present.ts';
import { openFrame, rootIdentifier } from '../runtime/wire-frame.ts';

function isMember<T extends number>(names: Readonly<Record<T, string>>, value: number): value is T {
    return Object.hasOwn(names, value);
}

/** A decoded number as a member of its closed set, typed by the set whose name table it is checked against; any other is refused. */
export function member<T extends number>(names: Readonly<Record<T, string>>, value: number, field: string): T {
    if (!isMember(names, value)) throw new Error(`unknown ${field} ${value}`);
    return value;
}

// Every Workshop buffer is size-prefixed and carries its WireRootIdentifier, checked by wire-frame.ts.

export function decodeWorkshopResponse(data: Buffer | Uint8Array): WorkshopResponse {
    return WorkshopResponse.getRootAsWorkshopResponse(openFrame(data, WireRootIdentifier.WorkshopResponse));
}

/** Resolve an exact compiled reservoir identity; array order is not its identity. */
export function storedEnergy(store: EnergyStoreReadRecord): number {
    return Math.fround(store.bulk() + store.remainder());
}

export function sourceEnergy(source: ElectricalSourceRecord): number;
export function sourceEnergy(source: ElectricalSourceRecord | null | undefined): number | undefined;
export function sourceEnergy(source: ElectricalSourceRecord | null | undefined): number | undefined {
    return source == null ? undefined : Math.fround(source.remainingBulk() + source.remainingRemainder());
}

/** The committed store a paid contact work names. A store-less work (a repeating hit) has none, which is a fixture error here. */
export function energyStore(response: WorkshopResponse, id: bigint | null): EnergyStoreReadRecord {
    if (id === null) throw new Error('A store-less contact work names no energy store');
    for (let i = 0; i < response.energyStoresLength(); i++) {
        const store = response.energyStores(i);
        if (store?.id() === id) return store;
    }
    throw new Error(`Missing committed energy store ${id}`);
}

/** One paid contact work of a committed read; the bench's first has slot 0. */
export function contactWork(read: WorkshopResponse, slot = 0): ContactWorkStoreRecord {
    return present(read.contactWorks(slot), `contact work ${slot}`);
}
/** The energy store that one contact work of a committed read draws on. */
export function workStore(read: WorkshopResponse, slot = 0): EnergyStoreReadRecord {
    return energyStore(read, contactWork(read, slot).store());
}
export function electricalSource(read: WorkshopResponse, slot = 0): ElectricalSourceRecord {
    return present(read.electrical(slot), `electrical source ${slot}`);
}
export function captureAt(read: WorkshopResponse, slot = 0): CaptureLatchRead {
    return present(read.captures(slot), `capture ${slot}`);
}
export function bodyAt(read: WorkshopResponse, slot: number): BodyRead {
    return present(read.bodies(slot), `body ${slot}`);
}

/** Contact-only reservoir fixtures expose counted hit batches and cumulative released work.
 * Each epoch starts with zero released work; recharge does not inflate a hit's debit. */
export function contactHits(responses: readonly WorkshopResponse[], slot = 0): { response: WorkshopResponse; count: number; debit: number }[] {
    const hits: { response: WorkshopResponse; count: number; debit: number }[] = [];
    let previous: WorkshopResponse | undefined;
    for (const response of responses) {
        const after = response.contactWorks(slot);
        const earlier = previous?.epoch() === response.epoch() ? previous : undefined;
        const before = earlier?.contactWorks(slot);
        if (after && after.occurrenceCount() > (before?.occurrenceCount() ?? 0)) {
            const released = energyStore(response, after.store()).released();
            const prior = earlier && before ? energyStore(earlier, before.store()).released() : 0;
            hits.push({ response, count: after.occurrenceCount(), debit: released - prior });
        }
        previous = response;
    }
    return hits;
}

export function decodeSavedConstruction(data: Uint8Array): SavedConstruction {
    const saved = SavedConstruction.getRootAsSavedConstruction(openFrame(data, WireRootIdentifier.SavedConstruction));
    const construction = saved.construction();
    if (construction === null) throw new Error('a SavedConstruction save without its construction');
    if (construction.settings() === null) throw new Error('a saved construction without its cadence settings');
    return saved;
}

/** The construction inside a save. */
export function savedConstruction(data: Uint8Array): ConstructionRecord {
    return present(decodeSavedConstruction(data).construction(), 'its saved construction');
}
export function puzzleOf(construction: ConstructionRecord): PuzzleRecord {
    return present(construction.puzzle(), 'the puzzle of its construction');
}
export function instanceAt(construction: ConstructionRecord, slot: number): InstanceRecord {
    return present(construction.instances(slot), `saved instance ${slot}`);
}
export function instancesOf(construction: ConstructionRecord): InstanceRecord[] {
    return Array.from({ length: construction.instancesLength() }, (_, slot) => instanceAt(construction, slot));
}
export function connectionAt(construction: ConstructionRecord, slot: number): ConnectionRecord {
    return present(construction.connections(slot), `saved connection ${slot}`);
}

/** The declared generic parameters of a saved instance, in saved order. */
export function parametersOf(instance: InstanceRecord): { key: string; value: number }[] {
    return Array.from({ length: instance.parametersLength() }, (_, slot) => {
        const entry = present(instance.parameters(slot), `parameter ${slot} of instance ${instance.id()}`);
        return { key: present(entry.key(), `the key of parameter ${slot} of instance ${instance.id()}`), value: entry.value() };
    });
}

/** One declared generic parameter of a saved instance, by its key; a missing key fails the suite. */
export function parameter(instance: InstanceRecord, key: string): number {
    const entry = parametersOf(instance).find(candidate => candidate.key === key);
    if (entry === undefined) throw new Error(`Instance ${instance.id()} has no declared parameter '${key}'`);
    return entry.value;
}

/** A struct of the wire that holds three components: whole cells or the offset inside one. */
interface WireAxes { x: () => number; y: () => number; z: () => number }
interface Components { x: number; y: number; z: number }
export interface BodyState { id: bigint; cell: Components; local: Components; rotation: Components & { w: number }; velocity: Components; angularVelocity: Components }

export function componentsOf(axes: WireAxes | null): Components {
    const vector = present(axes, 'a vector');
    return { x: vector.x(), y: vector.y(), z: vector.z() };
}

/** Where a body or a saved instance is, in metres. */
export function positionOf(placed: BodyRead | InstanceRecord): [number, number, number] {
    const cell = componentsOf(placed.cell()), local = componentsOf(placed.local());
    return [(cell.x + local.x) / 16, (cell.y + local.y) / 16, (cell.z + local.z) / 16];
}
export function rotationOf(placed: BodyRead | InstanceRecord): [number, number, number, number] {
    const rotation = present(placed.rotation(), 'a rotation');
    return [rotation.x(), rotation.y(), rotation.z(), rotation.w()];
}

/** The committed placement and motion of one body, for an exact comparison. */
export function bodyState(body: BodyRead): BodyState {
    const [x, y, z, w] = rotationOf(body);
    return {
        id: body.id(),
        cell: componentsOf(body.cell()),
        local: componentsOf(body.local()),
        rotation: { x, y, z, w },
        velocity: componentsOf(body.velocity()),
        angularVelocity: componentsOf(body.angularVelocity()),
    };
}

/** The committed state of one body with its centre of mass. */
export function stateWithCentre(body: BodyRead): BodyState & { com: Components } {
    return { ...bodyState(body), com: componentsOf(body.com()) };
}

/** What a save says about the bench, without the revision. */
interface AuthoredState extends Omit<SavedConstructionT, 'construction' | 'pack'> {
    construction: Omit<ConstructionRecordT, 'revision' | 'pack'>;
}

export function authoredState(bytes: Uint8Array | Buffer): AuthoredState {
    const { construction, ...save } = decodeSavedConstruction(bytes).unpack();
    // Admission requires construction, although the generated unpack type permits null.
    // The revision belongs to the current page.
    const { revision: _revision, ...authoredConstruction } = present(construction, 'its saved construction');
    return { ...save, construction: authoredConstruction };
}

type MockBody = Partial<Omit<BodyReadT, 'pack' | 'cell' | 'local' | 'rotation' | 'com' | 'velocity' | 'angularVelocity' | 'sleep'>> & {
    sleep?: BodySleepPhase;
    cell?: Partial<Omit<Vec3iT, 'pack'>>;
    local?: Partial<Omit<Vec3fT, 'pack'>>;
    rotation?: Partial<Omit<Quat4fT, 'pack'>>;
    com?: Partial<Omit<Vec3fT, 'pack'>>;
    velocity?: Partial<Omit<Vec3fT, 'pack'>>;
    angularVelocity?: Partial<Omit<Vec3fT, 'pack'>>;
};

export interface MockResponseParams extends Partial<Pick<WorkshopResponseT, 'sequence' | 'kind' | 'outcome' | 'reason' |
    'phase' | 'epoch' | 'tick' | 'revision' | 'publication' | 'cadence' | 'projection'>> {
    physicalRevision: bigint;
    session?: Uint8Array | number[];
    electrical?: (Partial<Omit<ElectricalSourceRecordT, 'pack' | 'enabled'>> & { enabled?: ElectricalEnable })[];
    contactWorks?: Partial<Omit<ContactWorkStoreRecordT, 'pack'>>[];
    energyStores?: Partial<Omit<EnergyStoreReadRecordT, 'pack'>>[];
    bodies?: MockBody[];
    captures?: (Partial<Omit<CaptureLatchReadT, 'pack'>> & Pick<CaptureLatchReadT, 'target'>)[];
    activationMemory?: Partial<Omit<ActivationMemoryRecordT, 'pack'>>[];
}

function withMockFields<T extends object>(row: T, fields: Partial<NoInfer<T>> | undefined): T {
    const defined = Object.entries(fields ?? {}).filter(([, value]: [string, unknown]) => value != null);
    return Object.assign(row, Object.fromEntries(defined));
}

function mockBody({ id, cell, local, rotation, com, velocity, angularVelocity, sleep }: MockBody): BodyReadT {
    return Object.assign(new BodyReadT(), {
        id: id ?? 1n,
        cell: withMockFields(new Vec3iT(), cell),
        local: withMockFields(new Vec3fT(), local),
        rotation: withMockFields(Object.assign(new Quat4fT(), { w: 1 }), rotation),
        com: withMockFields(new Vec3fT(), com),
        velocity: withMockFields(new Vec3fT(), velocity),
        angularVelocity: withMockFields(new Vec3fT(), angularVelocity),
        sleep: sleep ?? BodySleepPhase.Awake,
    });
}

export function encodeWorkshopResponse(params: MockResponseParams): Buffer {
    const builder = new flatbuffers.Builder(1024);
    const session = params.session ? WorkshopResponse.createSessionVector(builder, params.session) : 0;
    const bodies = structVector(builder, params.bodies?.map(mockBody), WorkshopResponse.startBodiesVector);
    const captures = structVector(builder, params.captures?.map(row => withMockFields(new CaptureLatchReadT(), row)),
        WorkshopResponse.startCapturesVector);
    const electrical = structVector(builder, params.electrical?.map(row =>
        withMockFields(Object.assign(new ElectricalSourceRecordT(), { id: 1n, owner: 1n, enabled: ElectricalEnable.Enabled, available: true }), row)),
        WorkshopResponse.startElectricalVector);
    const contactWorkRows = params.contactWorks?.map(row =>
        withMockFields<ContactWorkStoreRecordT>(Object.assign(new ContactWorkStoreRecordT(), { id: 1n, owner: 1n, store: 1n }), row)) ?? [];
    const contactWorks = contactWorkRows.length > 0
        ? WorkshopResponse.createContactWorksVector(builder, builder.createObjectOffsetList(contactWorkRows)) : 0;
    const energyStores = structVector(builder, params.energyStores?.map(row =>
        withMockFields(Object.assign(new EnergyStoreReadRecordT(), { id: 1n, owner: 1n }), row)), WorkshopResponse.startEnergyStoresVector);
    const memory = structVector(builder, params.activationMemory?.map(row =>
        withMockFields(Object.assign(new ActivationMemoryRecordT(), { node: 1n, kind: 6 }), row)), WorkshopResponse.startActivationMemoryVector);

    // The generated object packer always writes motion, even when empty. Use the direct builder to leave it absent.
    WorkshopResponse.startWorkshopResponse(builder);
    addResponseFields(builder, params);
    WorkshopResponse.addSession(builder, session);
    WorkshopResponse.addBodies(builder, bodies);
    WorkshopResponse.addCaptures(builder, captures);
    WorkshopResponse.addElectrical(builder, electrical);
    WorkshopResponse.addContactWorks(builder, contactWorks);
    WorkshopResponse.addEnergyStores(builder, energyStores);
    WorkshopResponse.addActivationMemory(builder, memory);
    const physicalCommit = Object.assign(new PhysicalCommitRevisionRecordT(), { value: params.physicalRevision });
    WorkshopResponse.addPhysicalCommit(builder, physicalCommit.pack(builder));
    builder.finishSizePrefixed(WorkshopResponse.endWorkshopResponse(builder), rootIdentifier(WireRootIdentifier.WorkshopResponse));
    return Buffer.from(builder.asUint8Array());
}

// A field that the test leaves out stays absent from the message.
function addResponseFields(builder: flatbuffers.Builder, params: MockResponseParams): void {
    if (params.sequence !== undefined) WorkshopResponse.addSequence(builder, params.sequence);
    if (params.kind !== undefined) WorkshopResponse.addKind(builder, params.kind);
    if (params.outcome !== undefined) WorkshopResponse.addOutcome(builder, params.outcome);
    if (params.reason !== undefined) WorkshopResponse.addReason(builder, params.reason);
    if (params.phase !== undefined) WorkshopResponse.addPhase(builder, params.phase);
    if (params.epoch !== undefined) WorkshopResponse.addEpoch(builder, params.epoch);
    if (params.tick !== undefined) WorkshopResponse.addTick(builder, params.tick);
    if (params.revision !== undefined) WorkshopResponse.addRevision(builder, params.revision);
    if (params.publication !== undefined) WorkshopResponse.addPublication(builder, params.publication);
    if (params.cadence !== undefined) WorkshopResponse.addCadence(builder, params.cadence);
    if (params.projection !== undefined) WorkshopResponse.addProjection(builder, params.projection);
}

function structVector(builder: flatbuffers.Builder, rows: flatbuffers.IGeneratedObject[] | undefined,
    start: (builder: flatbuffers.Builder, length: number) => void): flatbuffers.Offset {
    return rows?.length ? builder.createStructOffsetList(rows, start) : 0;
}

// A saved connection's from_socket and to_socket are the endpoint part's declared-port index: the port's position in that element's
// port list in the generated bundle (WorkshopAuthoringFlatBuffers writes it from DeclaredPorts, which reads only the bundle).
let declared: ReadonlyMap<string, readonly PortRole[]> | undefined;

function declaredRoles(): ReadonlyMap<string, readonly PortRole[]> {
    if (declared) return declared;
    const roles = new Map<string, readonly PortRole[]>();
    for (const element of listIn(readJson('../../elements/elements.bundle.json'), 'Elements')) {
        const id = textIn(fieldIn(element, 'Metadata'), 'Id');
        roles.set(id, listIn(element, 'Ports').map(port => {
            const name = textIn(port, 'Role');
            const role = PortRoleValues.find(value => PortRoleNames[value] === name);
            if (role === undefined) throw new Error(`The bundle's ${id} declares the unknown port role '${name}'.`);
            return role;
        }));
    }
    declared = roles;
    return roles;
}

/** The roles a saved instance's part declares, in declaration order: the role at index i is the port a socket i names. */
export function declaredPorts(construction: ConstructionRecord, instance: bigint): readonly PortRole[] {
    for (let i = 0; i < construction.instancesLength(); i++) {
        const record = construction.instances(i);
        if (record === null || record.id() !== instance) continue;
        const part = record.partId();
        const roles = part === null ? undefined : declaredRoles().get(part);
        if (roles === undefined) throw new Error(`Saved instance ${instance} names the part '${part}', which the bundle does not declare.`);
        return roles;
    }
    throw new Error(`The saved construction has no instance ${instance}.`);
}

/** The socket a saved connection carries for `role` on `instance`: that part's declared-port index of its one port with the role. */
export function declaredSocket(construction: ConstructionRecord, instance: bigint, role: PortRole): number {
    const roles = declaredPorts(construction, instance);
    const socket = roles.indexOf(role);
    if (socket === -1 || roles.lastIndexOf(role) !== socket) {
        throw new Error(`Saved instance ${instance} does not declare exactly one ${PortRoleNames[role]} port.`);
    }
    return socket;
}

/** Whether the construction saved a link of this domain from the one port to the other. */
export function hasConnection(construction: ConstructionRecord, source: bigint, target: bigint, domain: WorkshopConnectionDomain, from: PortRole, to: PortRole): boolean {
    // A saved link carries each endpoint's declared-port index for the role it joins.
    const fromSocket = declaredSocket(construction, source, from), toSocket = declaredSocket(construction, target, to);
    return Array.from({ length: construction.connectionsLength() }, (_, slot) => connectionAt(construction, slot)).some(edge =>
        edge.source() === source && edge.target() === target && member(WorkshopConnectionDomainNames, edge.domain(), 'connection domain') === domain &&
        edge.fromSocket() === fromSocket && edge.toSocket() === toSocket);
}
