"""Read-only overview against synthetic SPT profiles."""
import unittest
import test_currency as fixture
from studio import DB,store,js

class ReportTest(unittest.TestCase):
    setUp=fixture.CurrencyTest.setUp
    load=fixture.CurrencyTest.load

    def test_scope_and_prices(self):
        store(self.rt/DB/'templates/handbook.json',dict(Items=[dict(Id='box',Price=17)]))
        self.items.append(dict(_id='mod',parentId='wallet',slotId='mod',_tpl=fixture.USD))
        s=self.load()
        before=self.file.read_bytes()
        data=s.overview()
        self.assertEqual([v['amount'] for v in data['values']],[80,17])
        store(self.rt/DB/'templates/prices.json',dict(box=123))
        self.assertEqual(s.overview()['values'][0]['amount'],123)
        self.assertEqual(before,self.file.read_bytes())
        self.assertEqual(s.fp,fixture.Fixture(self.rt).fp)

    def test_unknown_and_duplicates(self):
        self.pmc['Quests']=[dict(qid='a',status=3),dict(qid='a',status=4)]
        s=self.load()
        data=s.overview()
        self.assertIn('无报价',[v['source'] for v in data['values']])
        self.assertIn('任务编号重复',[i['title'] for i in data['issues']])
        self.items.append(self.items[0])
        data=self.load().overview()
        self.assertEqual(data['values'],[])
        self.assertIn('物品编号重复',[i['title'] for i in data['issues']])

    def test_checks(self):
        self.items[1]['parentId']='nested'
        self.items[2]['location']['x']=10
        self.items[2]['upd']['StackObjectsCount']=101
        self.items.append(dict(_id='lost',_tpl='unknown'))
        issues={i['title'] for i in self.load().overview()['issues']}
        for expected in ['物品循环包含','找不到上级容器','疑似超出仓库边界','堆叠数量异常','缺少模板，请核对模组']:
            self.assertIn(expected,issues)

    def test_stats(self):
        self.pmc['Info'].update(Experience=0,Level=2)
        self.pmc['Stats']=dict(Eft=dict(OverallCounters=dict(Items=[
            dict(Key=['Sessions'],Value=4),dict(Key=['Survived'],Value=3),
            dict(Key=['Survived','Map'],Value=1)])))
        report=self.load().overview()
        self.assertIn('75.0%',report['summary'][2])
        self.assertIn('等级与经验不符',[i['title'] for i in report['issues']])

if __name__=='__main__':unittest.main()
