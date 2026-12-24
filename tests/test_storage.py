import unittest
import test_currency as fixture
from studio import RULEFILE,store,js,History

class Storage(unittest.TestCase):
    load=fixture.CurrencyTest.load
    def setUp(self):
        fixture.CurrencyTest.setUp(self)
        self.path=self.rt/RULEFILE
        self.path.parent.mkdir(parents=True)
        self.path.with_name('SPTWorkshop.Rules.dll').touch()
        store(self.path,dict(grids={},items={}))
    def test_organize(self):
        import copy
        c=copy.deepcopy(self.items[2]);c['_id']='another';c['location']['x']=2;c['upd']['StackObjectsCount']=25
        self.items.append(c)
        s=self.load();raw=self.file.read_bytes()
        plan,view=s.prepare({},[],task=dict(organize='merge'))
        self.assertEqual(view['removed'],1)
        h=History(self.rt,self.rt,lambda:None);h.commit(plan,s.titles)
        self.assertEqual(js(self.file.read_bytes())['characters']['pmc']['Inventory']['items'][2]['upd']['StackObjectsCount'],85)
        h.undo(s.who);self.assertEqual(self.file.read_bytes(),raw)
        c['upd']['SpawnedInSession']=True;c['location']['y']=1
        s=self.load()
        with self.assertRaises(ValueError):s.prepare({},[],task=dict(organize='merge'))
        self.assertTrue(s.prepare({},[],task=dict(organize='sort'))[0])
    def test_move(self):
        s=self.load()
        self.assertEqual(len(s.layout()),2)
        for pos in ([0,0],[3,0],[-1,1]):
            with self.assertRaises(ValueError):s.prepare({},[],task=dict(moves=dict(cash=pos)))
        before=self.file.read_bytes()
        plan,_=s.prepare({},[],task=dict(moves=dict(cash=[2,1])))
        h=History(self.rt,self.rt,lambda:None)
        h.commit(plan,s.titles)
        self.assertEqual(js(self.file.read_bytes())['characters']['pmc']['Inventory']['items'][2]['location'],dict(x=2,y=1))
        h.undo(s.who);self.assertEqual(self.file.read_bytes(),before)
    def test_expansion(self):
        s=self.load()
        key=next(k for k in s.runtimeLinks if k.endswith('.CellsH'))
        with self.assertRaises(ValueError):s.prepare({key:'2'},[])
        plans,_=s.prepare({key:'12'},[])
        self.assertEqual(set(plans),{RULEFILE})
        hist=History(self.rt,self.rt,lambda:None)
        hist.commit(plans,s.titles)
        self.assertEqual(js(self.path.read_bytes())['grids']['box']['hideout']['CellsH'],12)
        self.assertEqual(self.load().width,12)
        other=self.file.with_name('b'*24+'.json')
        data=js(self.file.read_bytes())
        data['characters']['pmc']['Inventory']['items'][2]['location']['x']=8
        store(other,data)
        with self.assertRaisesRegex(ValueError,'超出还原'):hist.undo('rules',False)
        self.assertEqual(self.load().width,12)
        other.unlink()
        hist.undo('rules',False)
        self.assertEqual(js(self.path.read_bytes())['grids'],{})
if __name__=='__main__':unittest.main()
