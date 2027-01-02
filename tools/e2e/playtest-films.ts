// Short clips of single parts for the playtest report: each part is built with what makes it move, seen from nearer, and filmed in a Run.
import { LinkEnd } from '../runtime/playtest-judgement.ts';
import type { MeantEnd, Shown } from '../runtime/playtest-judgement.ts';
import { Axis } from './playtest-camera.ts';
import { ConnectionTool, MenuButton } from './playtest-player.ts';
import type { Clip, Placed, Player, PointOf, ShippedPart } from './playtest-player.ts';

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
const pressedAt = (placed: Placed, right: number, up: number, front: number, meant: MeantEnd): PointOf =>
    ({ part: placed.part, at: [placed.at[0] + right, placed.at[1] + up, placed.at[2] + front], meant });
/** The place of a part's own point that takes something, so many metres from its middle, and the name that the game must then say. A press
 *  on the part takes its point only where one alone fits. */
const point = (placed: Placed, name: string, right: number, up: number, front: number): PointOf =>
    pressedAt(placed, right, up, front, { end: LinkEnd.Takes, words: `${placed.part.name}, ${name}` });
/** The place of a part's one point that turns a belt. The game does not name it, but names the part first. */
const turningOut = (placed: Placed, right: number, up: number, front: number): PointOf =>
    pressedAt(placed, right, up, front, { end: LinkEnd.Gives, words: placed.part.name });
/** The part hangs on a rope from an anchor that is not above it, so it swings. The rope is tied to the part, or to the point given.
 *  The anchor is placed first, because the game names a rope's older part first and so the hanging part as the end that takes. */
const onRope = (height: number, anchorHeight: number, tie: (part: Placed) => Placed | PointOf = part => part): SetUp => ({
    words: 'on a rope from a Rope anchor to one side of it', mustMove: true,
    build: async (player, id) => {
        const anchor = await player.place('rope_anchor', 0, anchorHeight), part = await player.place(id, 1.5, height);
        await player.connect(ConnectionTool.Rope, tie(part), anchor);
    },
});
/** The heavier Weight sinks and draws up the lighter one, which stands nearer to the player than the wheel. The two differ by little, so
 *  that the wheel turns slowly enough to watch. The part is placed first: between the Weights there is no room for it on the bench. */
const betweenWeights: SetUp = {
    words: 'with a Weight of 4 kg and, 0.3 m nearer to the player, one of 3 kg on the two ends of its rope', mustMove: true, mover: 'Weight',
    build: async (player, id) => {
        const wheel = await player.place(id, 0, 3.5), heavy = await player.place('weight', -0.6, 2);
        const light = await player.pull(await player.stand('weight', 0.6), Axis.Z, 0.3);
        await player.setNumber(light, 'Mass', 3);
        await player.connect(ConnectionTool.Rope, heavy, wheel, light);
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
/** The ball rolls down the Ramp into the first of four parts, and each topples the next. */
const inRow: SetUp = {
    words: 'the first of four in a row, with a Basketball that rolls down a Ramp into it', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.place('ball', -3.5, 1.5);
        await player.turn(await player.place('ramp', -2.4, 0.2), Axis.Z, -20);
        for (const x of [0, 0.7, 1.4, 2.1]) await player.stand(id, x);
    },
};
const onSlope: SetUp = {
    words: 'above a tilted Ramp', mustMove: true,
    build: async (player, id) => { await player.place(id, -0.8, 2); await player.turn(await player.place('ramp', 0, 1), Axis.Z, -20); },
};
/** The cup catches the ball and lifts it, and the ball falls back. On the run-up of ImpactScoopTests it stays on the perch. How far a run-up
 *  may differ from that one is not measured. */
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
        await player.connect(ConnectionTool.Belt, turningOut(part, 0.65, 0, 0.55), belt);
    },
};
/** The same motor without the part carries a ball to the right. */
const reversing: SetUp = {
    words: 'between an Electric motor and a Conveyor belt that carries its Basketball to the left', mustMove: true, mover: 'Electric motor',
    build: async (player, id) => {
        await player.place('ball', 2.6, 1.3);
        const { motor } = await drive(player, -4.8), part = await player.stand(id, -1.2), belt = await player.stand('conveyor', 1.8);
        await player.connect(ConnectionTool.Belt, motor, part);
        await player.connect(ConnectionTool.Belt, turningOut(part, 0.36, 0, 0.4), belt);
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
        await player.connect(ConnectionTool.Belt, slide, turningOut(part, 0.2, 0.35, -0.1));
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

/** Stands an Impact switch under a Basketball, which gives one signal soon after the start. */
const struck = async (player: Player, x: number): Promise<Placed> => { await player.place('ball', x, 3); return player.stand('switch', x); };
/** Stands a Boxing glove with power and a Basketball before it, so that a signal shows as a punch. */
const punching = async (player: Player, x: number): Promise<Placed> => {
    const battery = await player.stand('battery', x - 2), glove = await player.stand('boxing_glove', x);
    await player.stand('ball', x + 1.9);
    await player.connect(ConnectionTool.Power, battery, glove);
    return glove;
};
/** The gate has power, and its second input too for the two seconds that the timer runs. The Mixer shows what it lets through. */
const gated = (firstOn: boolean): SetUp => ({
    words: `with power at ${firstOn ? 'First all the time' : 'First never'} and at Second for two seconds from a Hold timer that a Basketball on an Impact switch starts, and wired to an Electric mixer`,
    mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        const trigger = await struck(player, -5.8), timer = await player.stand('hold_timer', -3.6), battery = await player.stand('battery', -1.6);
        const part = await player.stand(id, 0.6), mixer = await player.stand('mixer', 3.6);
        await player.connect(ConnectionTool.Signal, trigger, timer);
        await player.connect(ConnectionTool.Power, battery, timer);
        await player.connect(ConnectionTool.Power, battery, point(part, 'Power in', 0, -0.75, 0.55));
        if (firstOn) await player.connect(ConnectionTool.Power, battery, point(part, 'First', -0.94, 0.35, 0));
        // The mark of Second is moved away from First, to the left and down.
        await player.connect(ConnectionTool.Power, point(part, 'Second', -1.29, -0.8, 0), timer);
        await player.connect(ConnectionTool.Power, mixer, part);
    },
});
const holding: SetUp = {
    words: 'with power, started by a Basketball on an Impact switch, and wired to an Electric mixer', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        const trigger = await struck(player, -4.5), battery = await player.stand('battery', -2.3), part = await player.stand(id, 0), mixer = await player.stand('mixer', 3);
        await player.connect(ConnectionTool.Signal, trigger, part);
        await player.connect(ConnectionTool.Power, battery, part);
        await player.connect(ConnectionTool.Power, mixer, part);
    },
};
/** The clock gives its third signal after three seconds, and then the Mixer starts. */
const counting: SetUp = {
    words: 'with power, counting the signals of a Repeating clock, and wired to an Electric mixer', mustMove: true, mover: 'Electric mixer',
    build: async (player, id) => {
        const battery = await player.stand('battery', -4.5), clock = await player.stand('clock', -2.3), part = await player.stand(id, 0), mixer = await player.stand('mixer', 3);
        await player.connect(ConnectionTool.Power, battery, clock);
        await player.connect(ConnectionTool.Power, battery, part);
        await player.connect(ConnectionTool.Signal, clock, part);
        await player.connect(ConnectionTool.Power, mixer, part);
    },
};
/** The same hit sets the latch and, one second later, resets it. */
const latching: SetUp = {
    words: 'with power, set by a Basketball on an Impact switch, reset by a Delay one second later, and wired to an Electric mixer', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        const trigger = await struck(player, -5.8), delay = await player.stand('delay', -3.6), battery = await player.stand('battery', -1.6);
        const part = await player.stand(id, 0.6), mixer = await player.stand('mixer', 3.6);
        await player.connect(ConnectionTool.Signal, trigger, point(part, 'Set', -0.45, 0.72, 0));
        await player.connect(ConnectionTool.Signal, trigger, delay);
        await player.connect(ConnectionTool.Signal, point(part, 'Reset', 0.45, 0.72, 0), delay);
        await player.connect(ConnectionTool.Power, battery, part);
        await player.connect(ConnectionTool.Power, mixer, part);
    },
};
const delaying: SetUp = {
    words: 'between an Impact switch under a Basketball and a Boxing glove with power', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        const trigger = await struck(player, -5.8), part = await player.stand(id, -3.6), glove = await punching(player, 0.6);
        await player.connect(ConnectionTool.Signal, trigger, part);
        await player.connect(ConnectionTool.Signal, glove, part);
    },
};
const ticking: SetUp = {
    words: 'wired to a Battery and to a Boxing glove with power', mustMove: true, mover: 'Boxing glove',
    build: async (player, id) => {
        const battery = await player.stand('battery', -5.6), part = await player.stand(id, -3.4), glove = await punching(player, 0.6);
        await player.connect(ConnectionTool.Power, battery, part);
        await player.connect(ConnectionTool.Signal, part, glove);
    },
};
/** Its arrow points down. A Basketball is too wide for the ring. */
const detecting: SetUp = {
    words: 'turned on its side, under a Tennis ball, and wired to a Boxing glove with power', mustMove: true, mover: 'Tennis ball',
    build: async (player, id) => {
        await player.place('tennis', -4, 3.5);
        const part = await player.place(id, -4, 1.5), glove = await punching(player, 0.6);
        await player.connect(ConnectionTool.Signal, part, glove);
        await player.turn(part, Axis.Z, -90);
    },
};
const struckGlove: SetUp = {
    words: 'with power, before a Basketball, and wired to an Impact switch under another', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        const trigger = await struck(player, -4.5), battery = await player.stand('battery', -2), part = await player.stand(id, 0.3);
        await player.stand('ball', 2.2);
        await player.connect(ConnectionTool.Power, battery, part);
        await player.connect(ConnectionTool.Signal, trigger, part);
    },
};
const litByPlate: SetUp = {
    words: 'wired to a Pressure plate under a Bowling ball', mustMove: true, mover: 'Bowling ball',
    build: async (player, id) => {
        await player.place('bowling', -1.5, 1.5);
        await player.connect(ConnectionTool.Signal, await player.stand('pressure_plate', -1.5), await player.stand(id, 1.5));
    },
};
/** The marks of its points are spread out, so the press for Push out is to the right of its own place. */
const pushing: SetUp = {
    words: 'with power at Power in and Push out, before a Basketball', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.stand('ball', 0.7);
        const battery = await player.stand('battery', -3.4), part = await player.stand(id, -1);
        await player.connect(ConnectionTool.Power, battery, point(part, 'Power in', -0.45, -0.4, 0.5));
        await player.connect(ConnectionTool.Power, battery, point(part, 'Push out', 0.65, -0.4, 0.5));
    },
};
const cueing: SetUp = {
    words: 'with power at Power in and Strike, before a Pool ball', mustMove: true, mover: 'Pool ball',
    build: async (player, id) => {
        await player.stand('pool_ball', -0.2);
        const battery = await player.stand('battery', -4.5), part = await player.stand(id, -1.5);
        await player.connect(ConnectionTool.Power, battery, point(part, 'Power in', -1.35, 0.08, 0.3));
        await player.connect(ConnectionTool.Power, battery, point(part, 'Strike', 0.55, 0.08, 0.3));
    },
};
const flipping: SetUp = {
    words: 'with power at Power in and Strike, and a Basketball on its bat', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.place('ball', 0.7, 1.9);
        const battery = await player.stand('battery', -2.5), part = await player.place(id, 0, 1.2);
        await player.connect(ConnectionTool.Power, battery, point(part, 'Power in', -0.2, -0.25, 0.4));
        await player.connect(ConnectionTool.Power, battery, point(part, 'Strike', 0.94, -0.25, 0.4));
    },
};
/** The marks of its points are spread out, so the press for Up is to the right of its own place. */
const lifting: SetUp = {
    words: 'with power at Power in and Up, and a Basketball on its tray', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        const battery = await player.stand('battery', -3), part = await player.stand(id, 0);
        await player.connect(ConnectionTool.Power, battery, point(part, 'Power in', 0, 0, 0.65));
        await player.connect(ConnectionTool.Power, battery, point(part, 'Up', 1.06, 0, 0.65));
        await player.place('ball', 0, part.at[1] + 0.65);
    },
};
const reloading: SetUp = {
    words: 'with power at Power in, Send and Launcher back, under two Basketballs', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.place('ball', -0.3, 4.5); await player.place('ball', -0.3, 3.7);
        const battery = await player.stand('battery', -3.5), part = await player.place(id, 0, 2.5);
        for (const [name, right] of [['Power in', -1.25], ['Send', -0.22], ['Launcher back', 0.8]] as const) {
            await player.connect(ConnectionTool.Power, battery, point(part, name, right, -0.06, 0.6));
        }
    },
};
const toBlue: SetUp = {
    words: 'with power at Power in and Blue lane, under a Basketball', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.place('ball', -1.3, 2.1);
        const battery = await player.stand('battery', -3.8), part = await player.place(id, 0, 1.5);
        await player.connect(ConnectionTool.Power, battery, point(part, 'Power in', -1.36, 0.39, 0.61));
        await player.connect(ConnectionTool.Power, battery, point(part, 'Blue lane', 0.18, 0.18, 1.13));
    },
};
/** The second ball rolls in when the blade has changed over behind the first. */
const takingTurns: SetUp = {
    words: 'wired to a Battery, with a Basketball above its tray and another on a tilted Ramp behind it', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.turn(await player.place('ramp', -3.6, 2.1), Axis.Z, -8);
        await player.place('ball', -4.2, 2.7); await player.place('ball', -1.3, 2.1);
        const battery = await player.stand('battery', -3.8), part = await player.place(id, 0, 1.5);
        await player.connect(ConnectionTool.Power, battery, part);
    },
};
const blowing: SetUp = {
    words: 'wired to a Battery, with a Basketball in its foot', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        const ball = await player.place('ball', -1.2, 0.5), battery = await player.stand('battery', -3), part = await player.stand(id, 0.5);
        await player.connect(ConnectionTool.Power, battery, part);
        await player.pull(ball, Axis.X, 0.5);
    },
};
/** The Cannon is full after about two seconds. Until then the clock's signals do nothing. */
const loadedCannon: SetUp = {
    words: 'pointing up, loaded with a Basketball, and wired to a Battery and a Repeating clock', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.place('ball', 0.3, 2.7);
        const battery = await player.stand('battery', -4.5), clock = await player.stand('clock', -2.3), part = await player.place(id, 0, 1.5);
        await player.connect(ConnectionTool.Power, battery, clock);
        await player.connect(ConnectionTool.Power, battery, part);
        await player.connect(ConnectionTool.Signal, clock, part);
        await player.turn(part, Axis.Z, 75);
    },
};
const loadedBlaster: SetUp = {
    words: 'pointing up, loaded with a Tennis ball, and wired to a Repeating clock', mustMove: true, mover: 'Tennis ball',
    build: async (player, id) => {
        await player.place('tennis', 0, 2.2);
        const battery = await player.stand('battery', -4.5), clock = await player.stand('clock', -2.3), part = await player.place(id, 0, 1);
        await player.connect(ConnectionTool.Power, battery, clock);
        await player.connect(ConnectionTool.Signal, clock, part);
        await player.turn(part, Axis.Z, 90);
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
    ['domino', inRow],
    ['basket', under('ball', 'Basketball', 0, 1.4)],
    ['hook', onRope(1.5, 3)],
    ['hanging_bucket', onRope(0.5, 3.6, part => point(part, 'Handle rope', 0, 1.585, 0))],
    ['cage', onRope(0.9, 3.6)],
    ['pulley', betweenWeights],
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
    ...['both_gate', 'electrical_nand', 'electrical_xor'].map(id => [id, gated(true)] as const),
    ...['electrical_or', 'electrical_nor'].map(id => [id, gated(false)] as const),
    ['hold_timer', holding],
    ['counter', counting],
    ['latch', latching],
    ['delay', delaying],
    ['clock', ticking],
    ['ball_detector', detecting],
    ['boxing_glove', struckGlove],
    ['lamp', litByPlate],
    ['linear_pusher', pushing],
    ['pool_cue', cueing],
    ['flipper', flipping],
    ['docking_lift', lifting],
    ['reload_shuttle', reloading],
    ['diverter_powered', toBlue],
    ['diverter_alternating', takingTurns],
    ['airlift', blowing],
    ['cannon', loadedCannon],
    ['toy_revolver', loadedBlaster],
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
