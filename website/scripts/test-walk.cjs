const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const root = path.resolve(__dirname, '..');
class Element {
  constructor(attrs={}) {
    Object.assign(this, {bindings:{}, elements:{}, attributes:{}, dataset:{}}, attrs);
  }
  addEventListener(name, handler){this.bindings[name]=handler}
  fire(name){this.bindings[name]()}
  getAttribute(name){return this.attributes[name]}
  setAttribute(name,value){this.attributes[name]=value}
  removeAttribute(name){delete this.attributes[name]}
  querySelector(selector){return this.elements[selector]}
  querySelectorAll(selector){return this.elements[selector]}
  focus(){}
  scrollIntoView(){}
}
for (const lang of ['ar','en']) for (const slug of ['demo','start']) {
  const start = slug==='start';
  const file=fs.readFileSync(path.join(root,lang,slug,'index.html'),'utf8');
  assert.match(file, /data-finish href="[^"]+"><span>[^<]+<\/span><svg class="next"/);
  const ids=[...file.matchAll(/<article id="([^"]+)" class="walk-panel"/g)].map(m=>m[1]);
  assert.equal(ids.length,start?5:4);
  const nav=ids.map(id=>new Element({hash:'#'+id}));
  const panels=ids.map(id=>new Element({id}));
  const finish=new Element({attributes:{href:'../'},elements:{span:{textContent:'finish'}}});
  const progress={value:0,max:60};
  const play=start?new Element({elements:{progress,span:{}},dataset:{stop:'stop',play:'play'}}):null;
  const options=start?[]:panels.map(panel=>{
    const details={};
    const group=new Element({elements:{'[role=status]':{dataset:{yes:'yes',no:'no'}},'.walk-reason':{}}, closest:()=>panel});
    panel.elements.details=details;
    return new Element({parentElement:group,children:['0','1'].map(right=>new Element({dataset:{right}}))});
  });
  const document=new Element({documentElement:{lang},elements:{
    '.walk-nav a':nav,'.walk-panel':panels,'[data-finish]':finish,'.walk-play':play,
    '.walk-options':options, '.walk-pages':new Element(),'[data-language-link]':{}
  }});
  const window=new Element();
  let tick=null;
  const location={hash:''};
  vm.runInNewContext(fs.readFileSync(path.join(root,'assets','experience','walk.js'),'utf8'), {
    document,window,location,history:{replaceState:(_,__,hash)=>location.hash=hash},
    setInterval:handler=>(tick=handler,1),clearInterval:()=>tick=null
  });
  for(let i=0;i<ids.length;i++){
    assert.equal(panels.filter(panel=>!panel.hidden).length,1);
    assert.equal(panels[i].hidden,false);
    assert.equal(nav[i].getAttribute('aria-current'),'step');
    if(!start) {
      const group=options[i].parentElement;
      for(let j=0;j<2;j++) {
        options[i].children[j].fire('click');
        assert.equal(group.elements['[role=status]'].textContent,j?'yes':'no');
        assert.equal(group.elements['.walk-reason'].hidden,!j);
        assert.equal(panels[i].elements.details.open,true);
      }
    }
    if(i<ids.length-1) {
      assert.equal(finish.href,nav[i+1].hash);
      assert.equal(finish.elements.span.textContent,lang==='ar'?'التالي':'Next');
      location.hash=finish.href;window.fire('hashchange');
    }
  }
  assert.equal(finish.elements.span.textContent,'finish');
  assert.equal(finish.href,'../');
  if(start){
    play.fire('click');
    for(let i=0;i<60;i++){
      assert.equal(panels[Math.floor(i/12)].hidden,false);
      tick();
    }
    assert.equal(tick,null);
    play.fire('click');
    document.elements['.walk-pages'].fire('focusin');
    assert.equal(tick,null);
  }
  console.log(lang,slug,'ok');
}
