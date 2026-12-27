const {spawnSync} = require('node:child_process');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const Timer = require('./timer');
const reference = new Timer();
const commands = [], expected = [];
function send(action, n) {
  commands.push(action + ' ' + n);
  reference[action === 'set' ? 'setMinutes' : action](n);
  expected.push([reference.state,reference.minutes,reference.remaining]);
}
send('tick',0);
let t = 0;
for (const minutes of [1,2,25,60,99]) {
  send('reset',t);
  send('set',minutes);
  send('set',0);
  send('set',100);
  send('start',t);
  send('start',t+500);
  send('set',3);
  send('pause',t+1234);
  send('tick',t+9000);
  send('start',t+10000);
  const end = t+10000 + minutes*60000-1234;
  for(let now=t+10000;now<end;now+=1379) send('tick',now);
  send('tick',end-1);
  send('tick',end);
  send('tick',end+1);
  send('start',end+2);
  t = end+minutes*60000+400;
  send('pause',t);
}
const input = commands.join('\r\n')+'\r\n';
let first;
for(const name of ['Blood','Rattle-Rust']) {
  const file = 'dist/'+name+'/timer.exe';
  const p = spawnSync(file,{input,encoding:'utf8',timeout:15000,windowsHide:true});
  if(p.error) throw p.error;
  assert.equal(p.status,0,p.stderr);
  const lines = p.stdout.trim().split(/\r?\n/);
  assert.equal(lines.length,expected.length);
  lines.forEach((line,i)=>{
    const [state,min,ms]=line.split(' ');
    assert.deepEqual([state,+min,Math.ceil(+ms/1000)],expected[i],commands[i]);
    if(first) assert.equal(line,first[i],commands[i]);
  });
  first=lines;
  console.log(name,fs.statSync(file).size,'bytes,',lines.length,'responses OK');
}
