// Short clips of single parts for the playtest report: each part is built with what makes it move, seen from nearer, and filmed in a Run.
import type { Shown } from '../runtime/playtest-judgement.ts';
import { Axis } from './playtest-camera.ts';
import { ConnectionTool, MenuButton } from './playtest-player.ts';
import type { Clip, Placed, Player, ShippedPart } from './playtest-player.ts';

/** How a part is shown: what was built, said for the report, and how a player builds it on the empty bench. */
interface SetUp extends Shown { readonly build: (player: Player, id: string) => Promise<void> }

const alone: SetUp = { words: 'no set-up: shown alone', mustMove: false, build: async (player, id) => { await player.stand(id, 0); } };
const byItself: SetUp = { words: 'standing by itself', mustMove: true, build: alone.build };
const hungUp: SetUp = { words: 'placed above the bench', mustMove: true, build: async (player, id) => { await player.place(id, 0, 2.5); } };
const onBattery: SetUp = {
    words: 'wired to a Battery', mustMove: true,
    build: async (player, id) => { await player.connect(ConnectionTool.Power, await player.stand('battery', -2.5), await player.stand(id, 0.5)); },
};
/** Something falls on the part, a little to the left of its middle where that is what moves it. What falls is placed first: a click on a
 *  place that the part already takes would put it beside the part. */
const under = (ball: string, name: string, aside = 0, height = 2.8): SetUp => ({
    words: `under a ${name}`, mustMove: true, mover: name,
    build: async (player, id) => { await player.place(ball, aside, height); await player.stand(id, 0); },
});
/** The part hangs on a rope from an anchor that is not above it, so it swings. The rope is tied this far above the part's own middle. */
const onRope = (height: number, anchorHeight: number, tie = 0): SetUp => ({
    words: 'on a rope from a Rope anchor to one side of it', mustMove: true,
    build: async (player, id) => {
        const anchor = await player.place('rope_anchor', 0, anchorHeight), part = await player.place(id, 1.5, height);
        await player.connect(ConnectionTool.Rope, { ...part, at: [1.5, height + tie, 0] }, anchor);
    },
});
/** A Weight hangs on one side of the part, and the lighter Hook on the other. */
const betweenLoads: SetUp = {
    words: 'with a Weight and a Hook on the two ends of its rope', mustMove: true, mover: 'Weight',
    build: async (player, id) => {
        const weight = await player.place('weight', -1.2, 2), hook = await player.place('hook', 1.2, 0.6);
        await player.connect(ConnectionTool.Rope, weight, await player.place(id, 0, 3.5), hook);
    },
};
/** The door has room to open below it, and the ball is over its loose end. */
const raised: SetUp = {
    words: 'above the bench and under a Bowling ball', mustMove: true, mover: 'Bowling ball',
    build: async (player, id) => { await player.place('bowling', 0.2, 3.4); await player.place(id, 0, 1.8); },
};
const tilted: SetUp = {
    words: 'tilted, under a Basketball', mustMove: true, mover: 'Basketball',
    build: async (player, id) => { await player.place('ball', -0.8, 2.5); await player.turn(await player.place(id, 0, 1), Axis.Z, -20); },
};
const onSlope: SetUp = {
    words: 'above a tilted Ramp', mustMove: true,
    build: async (player, id) => { await player.place(id, -0.8, 2); await player.turn(await player.place('ramp', 0, 1), Axis.Z, -20); },
};
/** The cup catches the ball and lifts it, and the ball falls back. To stay on the perch it must come in as in ImpactScoopTests, from Ramps
 *  that stand within a centimetre or so; this player places them only to 0.1 m. */
const runUp: SetUp = {
    words: 'at the end of two tilted Ramps and a level one, with a Basketball above them that it lifts but does not keep', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.place('ball', -5.6, 4);
        await player.turn(await player.place('ramp', -4.8, 2.75), Axis.Z, -35);
        await player.turn(await player.place('ramp', -2.07, 1.48), Axis.Z, -15);
        await player.place('ramp', 0.94, 1.06);
        await player.place(id, 3, 2.1);
    },
};

/** Stands a Battery and an Electric motor wired to it, which turns whatever a belt joins to it. */
const drive = async (player: Player, x: number): Promise<{ readonly battery: Placed; readonly motor: Placed }> => {
    const battery = await player.stand('battery', x), motor = await player.stand('motor', x + 1.9);
    await player.connect(ConnectionTool.Power, battery, motor);
    return { battery, motor };
};
/** The place of a part's own point, so many metres from its middle. A press on the part takes its point only where one alone fits. */
const point = (placed: Placed, right: number, up: number, front: number): Placed =>
    ({ ...placed, at: [placed.at[0] + right, placed.at[1] + up, placed.at[2] + front] });

const driven: SetUp = {
    words: 'on a belt from an Electric motor', mustMove: true, mover: 'Electric motor',
    build: async (player, id) => { const { motor } = await drive(player, -3); await player.connect(ConnectionTool.Belt, motor, await player.stand(id, 1)); },
};
const carrying: SetUp = {
    words: 'on a belt from an Electric motor, under a Basketball', mustMove: true, mover: 'Electric motor',
    build: async (player, id) => {
        await player.place('ball', -0.2, 1.3);
        const { motor } = await drive(player, -4);
        await player.connect(ConnectionTool.Belt, motor, await player.stand(id, 0.6));
    },
};
const clutched: SetUp = {
    words: 'with power, between an Electric motor and a Conveyor belt with a Basketball', mustMove: true, mover: 'Electric motor',
    build: async (player, id) => {
        await player.place('ball', 1.4, 1.3);
        const { battery, motor } = await drive(player, -4.5), part = await player.stand(id, -0.7), belt = await player.stand('conveyor', 2.2);
        await player.connect(ConnectionTool.Power, battery, part);
        await player.connect(ConnectionTool.Belt, motor, part);
        await player.connect(ConnectionTool.Belt, point(part, 0.65, 0, 0.55), belt);
    },
};
/** The same motor without the part carries a ball to the right. */
const reversing: SetUp = {
    words: 'between an Electric motor and a Conveyor belt that carries its Basketball to the left', mustMove: true, mover: 'Electric motor',
    build: async (player, id) => {
        await player.place('ball', 2.6, 1.3);
        const { motor } = await drive(player, -4.8), part = await player.stand(id, -1.2), belt = await player.stand('conveyor', 1.8);
        await player.connect(ConnectionTool.Belt, motor, part);
        await player.connect(ConnectionTool.Belt, point(part, 0.36, 0, 0.4), belt);
    },
};
/** The slide shows when the shaft turns. The ball on the switch makes the timer give the part power for two seconds, and the slide waits. */
const stopping: SetUp = {
    words: 'between an Electric motor and a Screw slide, with power for two seconds from a Hold timer that a Basketball on an Impact switch starts',
    mustMove: true, mover: 'Electric motor',
    build: async (player, id) => {
        await player.place('ball', 4.6, 4.5);
        const { battery, motor } = await drive(player, -5), part = await player.stand(id, -1.6), slide = await player.stand('screw_slide', 0.4);
        const timer = await player.stand('hold_timer', 2.7), trigger = await player.stand('switch', 4.6);
        await player.connect(ConnectionTool.Power, battery, timer);
        await player.connect(ConnectionTool.Power, part, timer);
        await player.connect(ConnectionTool.Signal, trigger, timer);
        await player.connect(ConnectionTool.Belt, motor, part);
        // The marks of the part's two belt points stand close together. A press on its housing, clear of them, takes the one that fits.
        await player.connect(ConnectionTool.Belt, slide, point(part, 0.2, 0.35, -0.1));
    },
};
const generating: SetUp = {
    words: 'turned by an Electric motor and wired to a Powered gate', mustMove: true, mover: 'Electric motor',
    build: async (player, id) => {
        const { motor } = await drive(player, -3.5), part = await player.stand(id, 0.4), gate = await player.stand('powered_gate', 2.6);
        await player.connect(ConnectionTool.Belt, motor, part);
        await player.connect(ConnectionTool.Power, part, gate);
    },
};
/** The Fan blows at the middle of the wheel, which stands higher than its own. */
const inWind: SetUp = {
    words: 'in the wind of a Fan', mustMove: true, mover: 'Fan',
    build: async (player, id) => { const part = await player.stand(id, 1); await player.place('fan', -1.5, part.at[1]); },
};
/** The motor winds it until the clock's signal, one second later, lets it go. */
const winding: SetUp = {
    words: 'wound by an Electric motor and let go by a Repeating clock, under a Basketball', mustMove: true, mover: 'Electric motor',
    build: async (player, id) => {
        await player.place('ball', 0.8, 2.6);
        const { battery, motor } = await drive(player, -3.2), part = await player.stand(id, 0.8), clock = await player.stand('clock', 3);
        await player.connect(ConnectionTool.Power, battery, clock);
        await player.connect(ConnectionTool.Signal, clock, part);
        await player.connect(ConnectionTool.Belt, motor, part);
    },
};

/** What is built to show each part, by part id. A part that is not here is shown alone, and the report says so. */
const setUps: ReadonlyMap<string, SetUp> = new Map([
    ...['ball', 'baseball', 'bowling', 'cannonball', 'pool_ball', 'soccer', 'tennis', 'weight'].map(id => [id, hungUp] as const),
    ...['balloon', 'fan'].map(id => [id, byItself] as const),
    ...['motor', 'mixer', 'powered_gate'].map(id => [id, onBattery] as const),
    ...['spring', 'trampoline', 'bumper', 'switch', 'pressure_plate'].map(id => [id, under('ball', 'Basketball')] as const),
    ...['impact_lever', 'tipsy_platform'].map(id => [id, under('bowling', 'Bowling ball', -0.8)] as const),
    ...['mouse_motor', 'weight_tray', 'rack_pinion'].map(id => [id, under('bowling', 'Bowling ball')] as const),
    ['domino', under('ball', 'Basketball', -0.3)],
    ['basket', under('ball', 'Basketball', 0, 1.4)],
    ['hook', onRope(1.5, 3)],
    ['hanging_bucket', onRope(0.5, 3.6, 1.585)],
    ['cage', onRope(0.9, 3.6)],
    ['pulley', betweenLoads],
    ['trap_door', raised],
    ['ramp', tilted],
    ['passive_wheel', onSlope],
    ['passive_impact_scoop', runUp],
    ...['screw_slide', 'eccentric_cam', 'twin_cam', 'pausing_cam'].map(id => [id, driven] as const),
    ['conveyor', carrying],
    ['clutch', clutched],
    ['reverse_transmission', reversing],
    ['brake', stopping],
    ['dynamo', generating],
    ['windmill', inWind],
    ['wound_spring', winding],
]);

export interface Film extends Clip { readonly part: ShippedPart; readonly setUp: Shown }

/** Empties the Free workshop, builds the part there and films a Run from just before its start. The film is handed over as soon as it is
 *  written, so the report has it also when the game fails afterwards. The opening view keeps its angle; only its distance changes. */
export async function filmPart(player: Player, part: ShippedPart, made: (film: Film) => void): Promise<Film> {
    const setUp = setUps.get(part.id) ?? alone;
    await player.menuTop(MenuButton.StartAgain);
    await player.menuTop(MenuButton.ResetCamera);
    await setUp.build(player, part.id);
    await player.lookCloser(8);
    const film = { ...await player.filmRun(`film-${part.id}`), part, setUp };
    made(film);
    await player.checkRun(`filming ${part.name}`);
    await player.reset();
    await player.menuTop(MenuButton.ResetCamera);
    return film;
}
