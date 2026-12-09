'use strict';
const assert=require('node:assert/strict'),{selectTarget,commandOutcome}=require('./web/app');
const devices=[{id:'self',online:true,state:{}},{id:'offline',online:false,state:{}},{id:'private',online:true,state:null},{id:'a',online:true,state:{}},{id:'b',online:true,state:{}}];
assert.equal(selectTarget(devices,'self','private','b').id,'b');assert.equal(selectTarget(devices,'self','a','b').id,'a');assert.equal(selectTarget(devices,'self','offline','private').id,'a');assert.equal(selectTarget(devices.slice(0,3),'self','self','private'),null);
const p={id:'x',deadline:18000};
assert.equal(commandOutcome(p,[],17999),null);assert.equal(commandOutcome(p,[],18000),'timeout');assert.equal(commandOutcome(p,[{id:'x',status:'forwarded'}],19000),'forwarded');assert.equal(commandOutcome(p,[{id:'x',status:'rejected'}],0),'rejected');assert.equal(commandOutcome(p,[{id:'other',status:'forwarded'}],0),null);assert.equal(commandOutcome(null,[],20000),null);
console.log('PASS remote availability, target preference and acknowledgement timeout');
