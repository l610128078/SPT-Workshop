import unittest
import test_database as db
import test_currency as cu
from studio import CFG,Studio,js,transform
class ServiceTests(unittest.TestCase):
    setUp=db.DatabaseTests.setUp
    write=db.DatabaseTests.write
    disk=db.DatabaseTests.disk
    def test_market(self):
        self.write(CFG+'ragfair.json',dict(sell=dict(chance=dict(base=25,minSellChancePercent=5,maxSellChancePercent=75)),dynamic=dict(priceRanges=dict(default=dict(min=0.7,max=1.4)))))
        self.write(CFG+'insurance.json',dict(returnChancePercent=dict(t=75),returnTimeOverrideSeconds=0))
        s=Studio(self.rt)
        with self.assertRaises(ValueError):s.prepare({'ragfair/dynamic.priceRanges.default.min':'2'},[])
        self.assertEqual(len(s.presets['快速成交']),3)
        self.assertEqual(s.presets['完整快速回保']['insurance/returnTimeOverrideSeconds'],'60')
        plan,_=s.prepare(s.presets['快速成交'],[])
        self.assertEqual(list(plan),[CFG+'ragfair.json'])
class RepairTests(unittest.TestCase):
    setUp=cu.CurrencyTest.setUp
    load=cu.CurrencyTest.load
    def test_repair(self):
        self.items[1]['upd']=dict(Repairable=dict(Durability=5,MaxDurability=27))
        s=self.load()
        plan,_=s.prepare(s.presets['无损修复'],[])
        data=js(transform(self.file.read_bytes(),plan[s.profile]['steps'][0]))
        self.assertEqual(data['characters']['pmc']['Inventory']['items'][1]['upd']['Repairable'],dict(Durability=27,MaxDurability=27))
if __name__=='__main__':unittest.main()
