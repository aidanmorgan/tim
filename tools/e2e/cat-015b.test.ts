import assert from 'node:assert/strict';
import {test} from 'node:test';
import {mkdirSync} from 'node:fs';
import path from 'node:path';
import { PartMode, ToolKind, WorkshopDriver, WorkshopLevel } from './workshop-driver.ts';
import { lastOf } from './last-of.ts';
import { authoredState, bodyAt, bodyState, captureAt, componentsOf, contactHits, contactWork, decodeWorkshopResponse, instanceAt, parameter, positionOf, puzzleOf, savedConstruction, storedEnergy, workStore } from './workshop-wire.ts';
import { CaptureLatchPhase } from './.wire/curious-contraptions/wire.ts';
import type { ConstructionRecord, WorkshopResponse } from './.wire/curious-contraptions/wire.ts';

// Closed numeric sets; a lesson becomes the driver's level only where the level is chosen.
enum Lesson { Depth=5, Wall=6 }
enum Route { Paid = 0, Miss = 1 }
const evidence=path.resolve(process.env.CAT015B_EVIDENCE_DIR??(`.anvil/cat015b-${Date.now()}-${process.pid}`));
if(!evidence.startsWith(path.resolve('.anvil')+path.sep))throw new Error('Evidence must remain inside tim/.anvil');
mkdirSync(evidence); // Refuse an existing run directory: never overwrite earlier attempts.
console.log('CAT015B_EVIDENCE',evidence);
async function press(d:WorkshopDriver,x:number,y:number): Promise<void>{
    await d.page.mouse.move(x,y);await d.page.mouse.down();await d.page.waitForTimeout(70);
    await d.page.mouse.up();await d.page.waitForTimeout(200);
}
async function drag(d:WorkshopDriver,x:number,y:number,a:number,b:number): Promise<void>{
    await d.page.mouse.move(x,y);await d.page.mouse.down();await d.page.waitForTimeout(70);
    await d.page.mouse.move(a,b,{steps:12});await d.page.mouse.up();await d.page.waitForTimeout(250);
}
function position(saved: ConstructionRecord, i: number, a: number): number {
    return positionOf(instanceAt(saved, i))[a];
}
async function difficultyControls(d:WorkshopDriver): Promise<void>{
    // The existing slider is a real UI control. Verify committed saved precision at each endpoint,
    // then restore the original Balanced45 profile before construction.
    for(const [x,value,margin,speed,dwell,guide] of [[1040,0,.3,3,.15,12],[1396,1,.02,1.5,.35,0],[1200,.45,.174,2.325,.24,6.6]]){
        await press(d,1394,46);await press(d,x,350);
        await d.page.keyboard.press('Escape',{delay:70});
        const {slot:bytes}=await d.save();
        const savedFb = savedConstruction(bytes);
        assert.ok(Math.abs(puzzleOf(savedFb).precision()-value)<.001);
        const rx = instanceAt(savedFb, 1);
        assert.ok(Math.abs(parameter(rx,"capture_margin")-margin)<.002, `Receiver setting at precision ${value} margin`);
        assert.ok(Math.abs(parameter(rx,"capture_speed_limit")-speed)<.002, `Receiver setting at precision ${value} speed`);
        assert.ok(Math.abs(parameter(rx,"capture_dwell")-dwell)<.002, `Receiver setting at precision ${value} dwell`);
        assert.ok(Math.abs(parameter(rx,"force_maximum_acceleration")-guide)<.002, `Receiver setting at precision ${value} guide`);
    }
}
for(const lesson of [Lesson.Depth,Lesson.Wall]) {
    for(const route of [Route.Paid,Route.Miss]) {
        test(`CAT015b lesson ${lesson} route ${route} real UI and exact lifecycle`,async()=>{
            const d=await WorkshopDriver.launch(),reads:WorkshopResponse[]=[],events:WorkshopResponse[]=[],errors:string[]=[];
            d.page.on('console',m=>{const t=m.text();
                if(t.startsWith('CCGPU '))reads.push(decodeWorkshopResponse(Buffer.from(t.slice(6),'base64')));
                if(t.startsWith('CCGPU_RETAINED '))events.push(decodeWorkshopResponse(Buffer.from(t.slice(15),'base64')));
                if(m.type()==='error')errors.push(t);
            });d.page.on('pageerror',e=>errors.push(e.message));
            try{
                await d.selectLevel(lesson===Lesson.Depth?WorkshopLevel.BumperDepth:WorkshopLevel.WallAndBumper);
                await difficultyControls(d);
                await d.selectTool(ToolKind.Bumper);await d.placeOnCanvas(lesson===Lesson.Depth?720:505,620);
                if(lesson===Lesson.Depth&&route===Route.Paid){
                    await d.selectPartAt(720,620);await d.page.keyboard.press('q',{delay:1300});
                    await d.page.waitForTimeout(300);await d.setPartMode(PartMode.Move);
                    await d.page.keyboard.down('Shift');await drag(d,636,607,421,607);await d.page.keyboard.up('Shift');
                }
                if(lesson===Lesson.Wall&&route===Route.Paid){
                    await d.selectTool(ToolKind.Wall);await d.placeOnCanvas(655,424);await d.selectPartAt(655,424);
                    await d.setPartMode(PartMode.Resize);await d.page.keyboard.down('Shift');
                    await drag(d,785,424,695,424);await drag(d,655,350,655,180);await d.page.keyboard.up('Shift');
                    await d.page.keyboard.press('q',{delay:1300});await d.page.waitForTimeout(300);
                    await d.page.keyboard.down('Shift');await drag(d,556,404,515,404);await d.page.keyboard.up('Shift');
                }
                await d.page.keyboard.press('Escape',{delay:70});const {slot:initialBytes}=await d.save();
                const initial = savedConstruction(initialBytes);
                assert.equal(puzzleOf(initial).id(),lesson);assert.equal(initial.connectionsLength(),0);
                const fixture=lesson===Lesson.Depth?[[0,5,3],[0,.9,-2]]:[[-3,5,0],[-5,.9,0]];
                for(let i=0;i<2;i++)for(let a=0;a<3;a++)assert.ok(Math.abs(position(initial,i,a)-fixture[i][a])<.001);
                const bumperInst=instanceAt(initial, 2);
                assert.equal(parameter(bumperInst,'strength'),8);
                assert.ok(Math.abs(position(initial,2,1)-1)<.001);
                if(lesson===Lesson.Depth){
                    assert.equal(position(initial,2,0),0);
                    assert.ok(Math.abs(position(initial,2,2)-(route===Route.Paid?3.3:0))<.02);
                }else{
                    assert.ok(Math.abs(position(initial,2,0)+3.3)<.001);assert.equal(position(initial,2,2),0);
                    if(route===Route.Paid){
                        for(let a=0;a<3;a++)assert.ok(Math.abs(position(initial,3,a)-[-1,4,0][a])<.001);
                        const wallInst=instanceAt(initial, 3);
                        const dims = ['width', 'height', 'thickness'].map(key => parameter(wallInst, key));
                        for(let a=0;a<3;a++)assert.ok(Math.abs(dims[a]-[.4,6,1.5][a])<.001);
                    }
                }
                await d.page.screenshot({path:path.join(evidence,`${lesson}-${route}-authored.png`)});
                await d.reload();await d.load();assert.deepEqual(authoredState((await d.save()).slot),authoredState(initialBytes));
                const initialRead=lastOf(reads);
                await d.run();const samples=[];const start=Date.now();
                while(Date.now()-start<5200){const b=(await d.readLatestPose())?.bodies[0];if(b)samples.push(b);await d.page.waitForTimeout(40);}
                await d.pauseSimulation();const after=lastOf(reads);const solved=await d.readCaptured();
                // Story 9A.23 D9: the paid reads from the owner's stores (the occurrence rows are device-private).
                const paid=contactHits(events).filter(hit=>hit.debit>0).map(hit=>hit.response);
                const owner=instanceAt(initial, 2).id();
                const rings=await d.readAnimationSamplesForTarget(String((2n<<32n)+owner));
                assert.equal(solved,route===Route.Paid?1:0);
                if(lesson===Lesson.Depth&&route===Route.Miss){
                    assert.equal(paid.length,0);assert.equal(storedEnergy(workStore(after)),32);
                    assert.equal(contactWork(after).occurrenceCount(),0);assert.ok(rings.every(r=>r.value===0));
                }else{
                    assert.ok(paid.length>0);assert.ok(storedEnergy(workStore(after))<32);
                    const firstPaid=paid[0];
                    const angular=componentsOf(bodyAt(firstPaid, 0).angularVelocity()),spin=Math.hypot(angular.x,angular.y,angular.z);
                    assert.ok(spin>1,'Actual paid WASM contact retains friction-generated angular motion');
                    assert.ok(rings.some(r=>r.value>.5));assert.equal(rings.at(-1)?.value,0);
                }
                if(route===Route.Paid&&lesson===Lesson.Depth)assert.ok(samples.some(b=>b.vz < -2&&b.vy>2));
                if(route===Route.Paid&&lesson===Lesson.Wall){
                    assert.ok(samples.some(b=>b.vx>2),'Bumper launches toward Wall');
                    const returning=samples.find(b=>b.vx<0);
                    assert.ok(returning&&returning.px>-1.8&&returning.px<-1.5,
                        'Direction reverses at the declared Wall face plus ball radius, then reaches Receiver');
                }
                await d.page.screenshot({path:path.join(evidence,`${lesson}-${route}-outcome.png`)});
                await d.reset();const reset=lastOf(reads);
                assert.equal(storedEnergy(workStore(reset)),32);assert.equal(contactWork(reset).occurrenceCount(),0);
                assert.equal(reset.bodiesLength(),initialRead.bodiesLength());
                for(let i=0;i<reset.bodiesLength();i++)assert.deepEqual(bodyState(bodyAt(reset, i)),bodyState(bodyAt(initialRead, i)),'Every committed live body pose and velocity is restored exactly');
                assert.equal(captureAt(reset).phase(),CaptureLatchPhase.Clear);
                assert.equal(captureAt(reset).eventOrdinal(),0,'Captured event cleared');
                assert.equal((await d.readAnimationSamplesForTarget(String((2n<<32n)+owner))).at(-1)?.value??0,0,
                    'Bumper animation neutral after Reset');
                await d.page.screenshot({path:path.join(evidence,`${lesson}-${route}-reset.png`)});
                assert.deepEqual(authoredState((await d.save()).slot),authoredState(initialBytes));assert.deepEqual(errors,[]);
                const solvedBeforeReplay=await d.readCaptured();
                await d.run();await d.page.waitForTimeout(5200);await d.pauseSimulation();
                assert.equal((await d.readCaptured())-solvedBeforeReplay,route===Route.Paid?1:0,'Repeat Run reproduces intended outcome');
                await d.reset();assert.deepEqual(authoredState((await d.save()).slot),authoredState(initialBytes));assert.deepEqual(errors,[]);
                console.log(JSON.stringify({lesson,route,solved,paid:paid.length,remaining:after.contactWorksLength()>0?storedEnergy(workStore(after)):0,
                    bumper:[0,1,2].map(a=>position(initial,2,a)),samples}));
            }catch(error){console.error(JSON.stringify({lesson,route,errors}));
                await d.page.screenshot({path:path.join(evidence,`${lesson}-${route}-failure.png`)});throw error;}
            finally{await d.close();}
        });
    }
}
