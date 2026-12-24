import unittest
import test_storage as storage
import test_currency as base
from studio import DB,store,js,RULEFILE,History
T='b'*24
class Templates(unittest.TestCase):
    load=storage.Storage.load
    def setUp(self):
        storage.Storage.setUp(self)
        p=self.rt/DB/'templates/items.json'
        data=js(p.read_bytes())
        data[T]=dict(_type='Item',_name='tool',_parent='box',_props=dict(Weight=1.5,StackMaxSize=20,Width=1,Height=1,PenetrationPower=5))
        store(p,data)
    def test_runtime(self):
        s=self.load()
        keys=s.template_fields(T)
        self.assertEqual(len(keys),3)
        key='settings/items.'+T+'.Weight'
        plans,_=s.prepare({key:'0.4'},[])
        self.assertEqual(list(plans),[RULEFILE])
        h=History(self.rt,self.rt,lambda:None)
        h.commit(plans,s.titles)
        self.assertEqual(js(self.path.read_bytes())['items'][T]['Weight'],.4)
        h.undo('rules',False)
        self.assertFalse(js(self.path.read_bytes())['items'])
    def test_reject(self):
        for k in ['Width','StackMaxSize','Unknown']:
            with self.assertRaises(ValueError):self.load().prepare({'settings/items.'+T+'.'+k:'1'},[])
        with self.assertRaises(ValueError):self.load().template_fields(base.RUB)
if __name__=='__main__':unittest.main()
