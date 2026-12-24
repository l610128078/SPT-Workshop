"""Run with python tests/test_hideout.py. No game installation required."""
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'src/editor'))
from studio import Studio, History, DB, CFG, G, PRO, js, store

class Fixture(Studio):
    def rules(self):pass
    def player(self):pass
    def inventory(self):
        self.inv=self.pmc['Inventory']
        self.byid={x['_id']:x for x in self.inv['items']}
        self.width=10
        self.start=0
        self.items={str(n):dict(_props=dict(Grids=[dict(_name='hideout',_props=dict(cellsV=n*10,cellsH=10))])) for n in (1,2)}

def area(t,level=0,end=0):
    return dict(type=t,level=level,constructing=bool(end),completeTime=end,slots=[])

class HideoutTest(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.rt=Path(tmp.name)
        self.name='a'*24+'.json'
        self.file=self.rt/PRO/self.name
        self.db=self.rt/DB/'hideout/areas.json'
        for path in (self.file,self.db,self.rt/CFG/'trader.json'):
            path.parent.mkdir(parents=True)
        store(self.rt/G,dict(config=dict(exp=dict(level=dict(exp_table=[dict(exp=0)])))))
        store(self.rt/CFG/'trader.json',dict(updateTime=[]))
        self.defs=[dict(type=t,enabled=True,stages={str(n):dict(autoUpgrade=False) for n in range(3)})
                   for t in (3,4,10,11,22,25)]
        for n in (1,2):
            self.defs[0]['stages'][str(n)]['bonuses']=[dict(id='stash'+str(n),type='StashSize',templateId=str(n))]
        self.defs[1]['stages'].pop('2')
        store(self.db,self.defs)
        self.areas=[area(10),area(3,1,4102444800),area(11,2),area(4,0,1),area(22),area(25),area(99)]
        self.save()
        self.hist=History(self.rt,self.rt,lambda:None)

    def save(self):
        pmc=dict(Info=dict(Nickname='测试',Level=1),Inventory=dict(stash='s',items=[dict(_id='s',_tpl='1')]),Bonuses=self.defs[0]['stages']['1'].get('bonuses',[]),Skills={},Health={},
                 Hideout=dict(Areas=self.areas,Production={'keep':1}))
        data=dict(characters=dict(pmc=pmc,scav={}),untouched=True)
        self.original=json.dumps(data,indent=2,ensure_ascii=False).encode('utf-8-sig')
        self.file.write_bytes(self.original)

    def test_batch_and_undo(self):
        s=Fixture(self.rt)
        self.assertEqual([v['options'] for v in s.fields.values()],[['0','1','2'],['1','2'],['0','1','2'],['0','1']])
        plans,view=s.prepare({k:v['options'][-1] for k,v in s.fields.items()},[])
        self.assertEqual(list(plans),[PRO+self.name])
        self.assertEqual([v['new'] for v in view['changes']],['2','2','1'])
        self.assertEqual(self.file.read_bytes(),self.original)
        self.hist.commit(plans,s.titles)
        expected=js(self.original)
        pmc=expected['characters']['pmc']
        for a,n in zip(pmc['Hideout']['Areas'],[2,2,2,1]):
            a.update(level=n,constructing=False,completeTime=0)
        pmc['Inventory']['items'][0]['_tpl']='2'
        pmc['Bonuses'].append(self.defs[0]['stages']['2']['bonuses'][0])
        self.assertEqual(js(self.file.read_bytes()),expected)
        updated=Fixture(self.rt)
        updated.start=12
        with self.assertRaisesRegex(ValueError,'空间不足'):updated.prepare({list(s.fields)[1]:'1'},[])
        self.hist.undo(self.name)
        self.assertEqual(self.file.read_bytes(),self.original)

    def test_manual_levels(self):
        s=Fixture(self.rt)
        a,b,c,d=s.fields
        plans,_=s.prepare({a:'1',c:'0'},[])
        self.hist.commit(plans,s.titles)
        pmc=js(self.file.read_bytes())['characters']['pmc']
        self.assertEqual([x['level'] for x in pmc['Hideout']['Areas'][:4]],[1,1,0,0])
        self.assertTrue(pmc['Hideout']['Areas'][1]['constructing'])
        self.hist.undo(self.name)
        self.assertEqual(self.file.read_bytes(),self.original)

    def test_conflict_and_invalid_input(self):
        s=Fixture(self.rt)
        key=next(iter(s.fields))
        for values in ({key:'3'},{key:'-1'},{key:'1.5'},{key.replace('level','completeTime'):'2'},{list(s.fields)[1]:'0'}):
            with self.assertRaises(ValueError):s.prepare(values,[])
        plans,_=s.prepare({key:'1'},[])
        self.file.write_bytes(self.original+b' ')
        with self.assertRaises(ValueError):self.hist.commit(plans,s.titles)
        self.assertEqual(self.file.read_bytes(),self.original+b' ')

    def test_schema(self):
        before=Fixture(self.rt).fp
        self.defs[0]['enabled']=False
        self.defs[2]['stages']['1']['autoUpgrade']=True
        store(self.db,self.defs)
        s=Fixture(self.rt)
        self.assertNotEqual(s.fp,before)
        self.assertEqual(len(s.fields),2)
        self.db.unlink()
        self.assertFalse(Fixture(self.rt).fields)

    def test_bonus_and_energy(self):
        self.defs[2]['stages']['1']['bonuses']=[dict(id='power',type='MaximumEnergyReserve',value=10)]
        store(self.db,self.defs)
        data=js(self.original)
        data['characters']['pmc']['Health']={'Energy':dict(Current=100,Maximum=100)}
        store(self.file,data)
        for level,maximum in [('2',110),('1',110),('0',100)]:
            s=Fixture(self.rt)
            plans,_=s.prepare({next(iter(s.fields)):level},[])
            self.hist.commit(plans,s.titles)
            pmc=js(self.file.read_bytes())['characters']['pmc']
            self.assertEqual(pmc['Health']['Energy']['Maximum'],maximum)
            self.assertEqual(len(pmc['Bonuses']),1+(level!='0'))

    def test_linked_rack(self):
        self.areas=[area(24),area(25)]
        self.defs=[dict(type=t,_id=str(t),enabled=True,stages={
            '0':dict(container=''),'1':dict(container='1',autoUpgrade=False),'2':dict(container='2',autoUpgrade=False)})
            for t in (24,25)]
        store(self.db,self.defs)
        self.save()
        data=js(self.original)
        data['characters']['pmc']['Inventory']['items'].append(dict(_id='24',_tpl='1'))
        store(self.file,data)
        s=Fixture(self.rt)
        self.assertEqual(len(s.fields),1)
        key=next(iter(s.fields))
        plans,_=s.prepare({key:'2'},[])
        self.hist.commit(plans,s.titles)
        pmc=js(self.file.read_bytes())['characters']['pmc']
        self.assertEqual([a['level'] for a in pmc['Hideout']['Areas']],[2,2])
        self.assertEqual([x['_tpl'] for x in pmc['Inventory']['items']],['1','2','2'])
        self.assertEqual(pmc['Inventory']['hideoutAreaStashes'],{'24':'24','25':'25'})
        s=Fixture(self.rt)
        plans,_=s.prepare({key:'0'},[])
        self.hist.commit(plans,s.titles)
        self.assertEqual(len(js(self.file.read_bytes())['characters']['pmc']['Inventory']['items']),1)
        self.hist.undo(self.name)
        self.assertEqual(js(self.file.read_bytes())['characters']['pmc'],pmc)

    def test_busy(self):
        data=js(self.original)
        data['characters']['pmc']['Hideout']['Production']={'craft':{'RecipeId':'craft'}}
        store(self.file,data)
        store(self.db.with_name('production.json'),dict(recipes=[dict(_id='craft',areaType=11)]))
        s=Fixture(self.rt)
        with self.assertRaisesRegex(ValueError,'制作记录'):s.prepare({list(s.fields)[2]:'1'},[])

    def test_malformed(self):
        self.areas=[area(10),area(10),area(3,True),area(4,end=-1),dict(type=11),None]
        self.save()
        self.assertFalse(Fixture(self.rt).fields)

if __name__=='__main__':unittest.main()
