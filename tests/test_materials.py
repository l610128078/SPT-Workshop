"""Mixed task / next-stage demand, shared stock and grant/undo."""
import unittest
import test_currency as base
from studio import DB,store,js,History

T='d'*24
class Materials(unittest.TestCase):
    load=base.CurrencyTest.load
    def setUp(self):
        base.CurrencyTest.setUp(self)
        self.db=self.rt/DB
        items=self.db/'templates/items.json'
        templates=js(items.read_bytes())
        templates['tools']=dict(_name='Tool')
        templates[T]=dict(_type='Item',_parent='tools',_props=dict(Width=1,Height=1,StackMaxSize=100))
        store(items,templates)
        store(self.db/'locales/global/ch.json',{T+' Name':'材料','q name':'任务甲'})
        for item in self.items[2:]:
            item['_tpl']=T
        self.items[3]['upd']['SpawnedInSession']=True
        self.task=dict(qid='q',status=2)
        self.target=dict(id='c',conditionType='HandoverItem',target=[T],value=75)
        self.pmc.update(Quests=[self.task],TaskConditionCounters={'c':dict(sourceId='q',value=5)},
                        Hideout=dict(Areas=[dict(type=10,level=0,constructing=False,completeTime=0)]))
        self.stage=dict(type='Item',templateId=T,count=25,isSpawnedInSession=True)
        (self.db/'hideout').mkdir()
    def read(self):
        store(self.db/'templates/quests.json',dict(q=dict(conditions=dict(AvailableForFinish=[self.target]))))
        store(self.db/'hideout/areas.json',[dict(type=10,enabled=True,stages={
            '0':dict(autoUpgrade=False),'1':dict(autoUpgrade=False,requirements=[self.stage]),
            '2':dict(autoUpgrade=False,requirements=[dict(self.stage,count=500)])})])
        return self.load()
    def test_priority_and_progress(self):
        rows=self.read().materials()['rows']
        self.assertEqual([(r['kind'],r['allocated'],r['missing']) for r in rows],[('藏身处',20,5),('任务',60,10)])
        self.stage['isSpawnedInSession']=False
        rows=self.read().materials()['rows']
        self.assertEqual([r['missing'] for r in rows],[0,15])
    def test_completed_and_building(self):
        self.task['completedConditions']=['c']
        self.pmc['Hideout']['Areas'][0]['constructing']=True
        self.assertFalse(self.read().materials()['rows'])
    def test_manual(self):
        self.target['target']=[T,base.USD]
        self.stage['isFunctional']=True
        report=self.read().materials()
        self.assertEqual(len(report['issues']),2)
        self.assertEqual(report['rows'],[])
    def test_stale(self):
        s=self.read()
        self.target['value']=80
        self.assertNotEqual(s.fp,self.read().fp)
    def test_no_space(self):
        self.stage['count']=1500
        s=self.read()
        before=self.file.read_bytes()
        with self.assertRaisesRegex(ValueError,'空格不足'):s.prepare({},[dict(id=T,qty=1480,fir=True)])
        self.assertEqual(self.file.read_bytes(),before)
    def test_apply_and_undo(self):
        s=self.read()
        before=self.file.read_bytes()
        orders=[dict(id=r['id'],qty=r['missing'],fir=r['fir']) for r in s.materials()['rows']]
        plans,_=s.prepare({},orders)
        self.assertEqual(self.file.read_bytes(),before)
        hist=History(self.rt,self.rt,lambda:None)
        hist.commit(plans,s.titles)
        self.assertEqual([r['missing'] for r in base.Fixture(self.rt).materials()['rows']],[0,0])
        hist.undo(s.who,False)
        self.assertEqual(self.file.read_bytes(),before)
if __name__=='__main__':unittest.main()
