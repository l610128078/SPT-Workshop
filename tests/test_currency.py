"""Offline fixtures for warehouse balances and the SPT 5.0 PMC store."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'src/editor'))
from studio import History, Studio, CFG, DB, PRO, G, CURRENCY, store, js, transform

RUB,USD,EUR,GP=CURRENCY
TOTAL='p/characters.pmc.Inventory.currencyTotal.'
TC='p/characters.pmc.TarCoinBalance'

class Fixture(Studio):
    def rules(self):pass
    def player(self):pass

class CurrencyTest(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.rt=Path(tmp.name)
        self.file=self.rt/PRO/('a'*24+'.json')
        def dump(path,data):
            path.parent.mkdir(parents=True,exist_ok=True)
            store(path,data)
        dump(self.rt/G,dict(config=dict(exp=dict(level=dict(exp_table=[dict(exp=0)])))))
        dump(self.rt/CFG/'trader.json',dict(updateTime=[]))
        templates={'money':dict(_name='Money'),'box':dict(_props=dict(Width=1,Height=1,
            Grids=[dict(_name='hideout',_props=dict(cellsH=3,cellsV=3))]))}
        for tid in CURRENCY:
            templates[tid]=dict(_type='Item',_parent='money',_props=dict(Width=1,Height=1,StackMaxSize=100))
        dump(self.rt/DB/'templates/items.json',templates)
        dump(self.rt/DB/'templates/handbook.json',dict(Items=[]))
        dump(self.rt/DB/'locales/global/ch.json',{t+' Name':n for t,n in CURRENCY.items()})
        def pile(uid,parent,x,count):
            return dict(_id=uid,_tpl=RUB,parentId=parent,slotId='hideout',location=dict(x=x,y=0),upd=dict(StackObjectsCount=count))
        self.items=[dict(_id='stash',_tpl='box'),dict(_id='wallet',_tpl='box',parentId='stash',
                    slotId='hideout',location=dict(x=0,y=0)),pile('cash','stash',1,60),
                    pile('nested','wallet',0,20),pile('equipped','pockets',0,70)]
        self.pmc=dict(Info=dict(Nickname='Demo',Level=1),Health={},Skills={},TarCoinBalance=9,
                      Inventory=dict(stash='stash',items=self.items))
        dump(self.file,dict(characters=dict(pmc=self.pmc,scav=dict(TarCoinBalance=3))))

    def load(self):
        store(self.file,dict(characters=dict(pmc=self.pmc,scav=dict(TarCoinBalance=3))))
        return Fixture(self.rt)

    def preview(self,values):
        s=self.load()
        raw=self.file.read_bytes()
        plans,view=s.prepare(values,[])
        self.assertEqual(self.file.read_bytes(),raw)
        steps=plans[s.profile]['steps']
        out=raw
        for patch in steps:out=transform(out,patch)
        doc=js(out)
        for patch in reversed(steps):out=transform(out,patch,True)
        self.assertEqual(out,raw)
        self.assertEqual(doc['characters']['scav']['TarCoinBalance'],3)
        pmc=doc['characters']['pmc']
        self.assertNotIn('currencyTotal',pmc['Inventory'])
        return pmc,view

    def test_totals_and_split(self):
        s=self.load()
        self.assertEqual(s.fields[TOTAL+RUB]['value'],'80')
        self.assertTrue(all(x['group']=='货币余额' for x in s.result()['fields'][:5]))
        p,v=self.preview({TOTAL+RUB:'321',TOTAL+USD:'25',TC:'2147483647'})
        self.assertEqual(p['TarCoinBalance'],2147483647)
        items=p['Inventory']['items']
        self.assertEqual([i['upd']['StackObjectsCount'] for i in items[2:]],[100,100,70,100,21,25])
        self.assertEqual(len({(i['location']['x'],i['location']['y']) for i in items[5:]}),3)
        self.assertEqual(v['stacks'],3)

    def test_clear_and_create(self):
        p,v=self.preview({TOTAL+RUB:'0',TOTAL+GP:'2',TC:'0'})
        self.assertEqual(v['removed'],2)
        self.assertEqual(p['Inventory']['items'][:3],self.items[:2]+self.items[4:])
        self.assertEqual(p['TarCoinBalance'],0)

    def test_protected(self):
        self.pmc['favorites']=['cash']
        with self.assertRaises(ValueError):self.preview({TOTAL+RUB:'0'})
        p,_=self.preview({TOTAL+RUB:'1'})
        self.assertEqual(p['Inventory']['items'][2]['upd']['StackObjectsCount'],1)

    def test_fir_and_missing_update(self):
        self.items[2]['upd']['SpawnedInSession']=True
        del self.items[3]['upd']
        p,_=self.preview({TOTAL+RUB:'120'})
        self.assertEqual(p['Inventory']['items'][2],self.items[2])
        self.assertEqual(p['Inventory']['items'][3]['upd']['StackObjectsCount'],60)

    def test_missing_and_invalid(self):
        del self.pmc['TarCoinBalance']
        self.assertEqual(self.preview({TC:'6'})[0]['TarCoinBalance'],6)
        for val in ['-1','1.01','1e3','2147483648','true']:
            with self.assertRaises(ValueError):self.preview({TC:val})
        self.pmc['TarCoinBalance']=False
        self.assertNotIn(TC,self.load().fields)

    def test_tc_history(self):
        self.pmc['TarCoinBalance']=0
        s=self.load()
        history=History(self.rt,self.rt/'tool',lambda:None)
        history.home.mkdir()
        self.assertIsNone(history.original_tc(s.who,self.file.read_bytes()))
        for amount in ('2147123417','99'):
            s=Fixture(self.rt)
            plans,_=s.prepare({TC:amount},[])
            history.commit(plans,s.titles)
            self.assertEqual(history.original_tc(s.who,self.file.read_bytes()),'0')
            self.assertEqual(Fixture(self.rt).fields[TC]['value'],amount)
        self.assertIsNone(history.original_tc('b'*24+'.json',self.file.read_bytes()))
        ident=history.index()[s.who][0]
        old=history.load(ident)
        del old['files'][s.profile]['tcBefore']
        store(history.tx/(ident+'.json'),old)
        self.assertEqual(history.original_tc(s.who,self.file.read_bytes()),'0')
        self.assertIsNone(history.original_tc(s.who,self.file.read_bytes()+b' '))
        history.undo(s.who,True)
        self.assertIsNone(history.original_tc(s.who,self.file.read_bytes()))
        self.assertEqual(Fixture(self.rt).fields[TC]['value'],'0')

    def test_full_and_conflict(self):
        self.items[1]['location']['y']=2
        s=self.load()
        raw=self.file.read_bytes()
        with self.assertRaisesRegex(ValueError,'不足'):s.prepare({TOTAL+USD:'1',TC:'16'},[])
        with self.assertRaisesRegex(ValueError,'单堆'):s.prepare({TOTAL+RUB:'10',next(k for k in s.stacks if k.endswith('StackObjectsCount')):'7'},[])
        with self.assertRaisesRegex(ValueError,'分开'):s.prepare({TOTAL+RUB:'10'},[],['cash'])
        self.assertEqual(raw,self.file.read_bytes())

if __name__=='__main__':unittest.main()
