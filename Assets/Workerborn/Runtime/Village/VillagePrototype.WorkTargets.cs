using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private readonly Dictionary<WorkSite,Transform[]> targets = new();
        private Transform bathCloth, spool, workLog, raisedShelf;
        private readonly Vector3[] berryPoints = {
            new(-.48f,.59f,-.19f),new(-.27f,.7f,.17f),new(.02f,.69f,-.32f),
            new(.22f,.7f,.21f),new(.48f,.57f,-.13f)
        };

        private void MakeTargets(WorkSite site,Transform root)
        {
            var stock = new Transform[5];
            switch (site)
            {
                case WorkSite.Berry:
                    for(int i=0;i<5;i++)
                        stock[i]=Piece(root,berryPoints[i],Vector3.one*.143f,new Color(.93f,.135f,.08f),0,PrimitiveType.Sphere);
                    break;
                case WorkSite.Field:
                case WorkSite.Bank:
                case WorkSite.Tin:
                    bool field=site==WorkSite.Field;
                    for(int i=0;i<5;i++)
                    {
                        var point = new Vector3((i-2)*(field?.36f:.245f),field?.38f:.535f,i%2==0?-.36f:.15f);
                        stock[i]=field ? Prop(settings.workCrop,root,point,.275f) :
                            Piece(root,point,new Vector3(.23f,.16f,.19f),site==WorkSite.Tin ? Color.gray : Iron,13*i);
                    }
                    break;
                case WorkSite.Store:
                    stock=new Transform[4];
                    raisedShelf=Piece(root,new Vector3(0,.64f,-.47f),new Vector3(1.5f,.085f,.38f),Timber);
                    for(int i=0;i<4;i++)
                        stock[i]=Prop(settings.campBag,root,new Vector3((i-1.5f)*.35f,.69f,-.47f),.29f);
                    break;
                case WorkSite.Wash:
                    bathCloth=Piece(root,new Vector3(0,.71f,-.16f),new Vector3(.64f,.066f,.36f),CanvasCloth,-8);
                    break;
                case WorkSite.Mill:
                    spool=Piece(root,new Vector3(-.44f,.62f,-.25f),new Vector3(.18f,.16f,.18f),CanvasCloth,0,PrimitiveType.Cylinder);
                    break;
                case WorkSite.Wood:
                    workLog=Prop(settings.workWood,root,new Vector3(0,.46f,-.45f),.26f);
                    break;
                default: return;
            }
            targets[site]=stock;
        }

        internal static int TouchCount(Handwork task) => task.AtBench ? 0 : task.Order.Game switch
        {
            Craft.Gather => 5, Craft.Sow => task.Order.Goal,
            Craft.Weave or Craft.Scrub => 2, Craft.Strike or Craft.Heat => 1, _ => 0
        };

        internal Vector3 WorkCenter(Handwork task) => sites[task.Order.Site].transform.TransformPoint(
            task.Order.Site switch
            {
                WorkSite.Field => new Vector3(0,.33f,-.23f),
                WorkSite.Line => new Vector3(0,1.04f,0),
                WorkSite.Cistern => new Vector3(0,.64f,-.26f),
                WorkSite.Table => new Vector3(0,.8f,0),
                _ => new Vector3(0,.61f,-.18f)
            });

        private Vector3 TouchPoint(Handwork task, int i)
        {
            var site=task.Order.Site;
            var root=sites[site].transform;
            if (task.Order.Game==Craft.Gather) return targets[site][i].position;
            if (task.Order.Game==Craft.Sow)
            {
                if(site==WorkSite.Table) return servings[i].position+Vector3.up*.07f;
                if(site==WorkSite.Field) return planted[i].position;
                return targets[site][i].position+Vector3.up*.13f;
            }
            float side=i==0 ? -1:1;
            return site switch
            {
                WorkSite.Wood => workLog.position+new Vector3(task.Order.Game==Craft.Scrub?.29f*side:0,.13f,0),
                WorkSite.Line => root.TransformPoint(side*.46f,task.Order.Id==Milestone.Rack?1.43f:1,-.05f),
                WorkSite.Wash => bathCloth.position+Vector3.right*side*.26f,
                WorkSite.Mill => wheel.position+Vector3.up*.46f,
                WorkSite.Cistern => root.TransformPoint(task.Order.Game==Craft.Scrub?.22f*side:0,.55f,-.63f),
                WorkSite.Store => root.TransformPoint((task.Done%3-1)*.5f,.67f,-.47f),
                WorkSite.Bank => root.TransformPoint(side*.39f,.53f,-.21f),
                _ => root.TransformPoint((task.Done%3-1)*.22f,.56f,-.24f)
            };
        }

        internal Vector3? Contact(Handwork t)
        {
            int count=TouchCount(t);
            if (count==0 || t.Order.Game==Craft.Strike || !sites.ContainsKey(t.Order.Site) ||
                t.Order.Game==Craft.Gather && !targets.ContainsKey(t.Order.Site)) return null;
            int index=t.LastPart>=0 ? t.LastPart : t.Next;
            return TouchPoint(t,Mathf.Clamp(index,0,count-1)) + Vector3.up*.065f;
        }

        internal void ProjectWork(HandworkLayout layout,Handwork task)
        {
            layout.LocationCount=TouchCount(task);
            if (layout.LocationCount==0) return;
            float w=worldCamera.pixelWidth,h=worldCamera.pixelHeight;
            float scale=Mathf.Max(.01f,Mathf.Min(w/1280,h/720));
            for(int i=0;i<layout.LocationCount;i++)
            {
                var p=worldCamera.WorldToScreenPoint(TouchPoint(task,i));
                layout.Locations[i]=(640+(p.x-w/2)/scale,360-(p.y-h/2)/scale);
            }
        }

        private static Color Dyed(int choice) => choice==1 ? new Color(.16f,.44f,.54f) : new Color(.62f,.28f,.24f);

        private void ShowCloth(StationWork work)
        {
            bool wet=work.Order.Id!=Milestone.Dry;
            var cloth=wet?bathCloth:dryClothes;
            if (cloth==null) return;
            bool rinse=work.Order.Id==Milestone.Rinse;
            float f=work.Batch.index==0 ? 0 : work.Step.Timed ? work.Progress : 1;
            Color dye=rinse ? CanvasCloth : Dyed(wet?work.Batch.choice+1:lastTown.colour);
            f = Mathf.Round(f*48)/48;
            var tint=wet ? Color.Lerp(CanvasCloth,dye*.72f,f) : Color.Lerp(dye*.72f,dye,f);
            cloth.gameObject.SetActive(true);
            cloth.GetComponent<Renderer>().sharedMaterial=Paint(new Color(tint.r,tint.g,tint.b,1));
        }

        internal void ShowTouch(Handwork t,WorkSite? only = null)
        {
            var id=t?.Order.Id;
            if (bathCloth!=null && (!only.HasValue || only==WorkSite.Wash))
            {
                bool wash=id==Milestone.Wash;
                var active=State.WorkAt(WorkSite.Wash);
                bathCloth.gameObject.SetActive(wash || active?.Id is Milestone.Wash or Milestone.Rinse or Milestone.Dye or Milestone.DyeAgain);
                float slide=wash && t.LastPart>=0 ? (t.LastPart==0?-.12f:.12f):0;
                bathCloth.localPosition=new Vector3(slide,.71f,-.16f);
                if(wash || active?.Id==Milestone.Wash)
                    bathCloth.GetComponent<Renderer>().sharedMaterial=Paint(Color.Lerp(Leather,CanvasCloth,wash?(float)t.Fraction:0));
            }
            if (spool!=null && (!only.HasValue || only==WorkSite.Mill))
            {
                float part=t?.Spinning==true ? (float)t.Fraction : lastTown.products.Has(Product.Yarn)?1:0;
                spool.localScale=new Vector3(.06f+.17f*part,.16f,.06f+.17f*part);
            }
            if (dryClothes!=null && (!only.HasValue || only==WorkSite.Line))
                dryClothes.localScale=new Vector3(id==Milestone.Dry ? .32f+.59f*(float)t.Fraction : .91f,.85f,.065f);
            if (faucet!=null && lastTown.era==2 && !lastTown.Past(Milestone.Remove))
            {
                float loosen=id==Milestone.Remove ? (float)t.Fraction:0;
                faucet.localRotation=Quaternion.AngleAxis(loosen*18,Vector3.forward);
            }
            else if (faucet!=null) faucet.localRotation=Quaternion.identity;
            if (workLog!=null && (!only.HasValue || only==WorkSite.Wood))
                workLog.localRotation=Quaternion.AngleAxis(id is Milestone.Chop or Milestone.Spark ? t.Done*12:0,Vector3.forward);
            if (raisedShelf!=null && (!only.HasValue || only==WorkSite.Store))
            {
                float raised=id==Milestone.Raise ? (float)t.Fraction : lastTown.Past(Milestone.Raise) || lastTown.era>3?1:0;
                raisedShelf.localPosition=new Vector3(0,.14f+.5f*raised,-.47f);
                var bags=targets[WorkSite.Store];
                for(int i=0;i<bags.Length;i++) bags[i].gameObject.SetActive(id==Milestone.Sort ? (t.Mask&1<<i)!=0 : lastTown.Past(Milestone.Sort));
            }
            foreach(var entry in targets)
            {
                if (only.HasValue && entry.Key!=only.Value) continue;
                if (entry.Key is not (WorkSite.Field or WorkSite.Bank or WorkSite.Tin or WorkSite.Berry)) continue;
                bool active=t?.Order.Site==entry.Key && t.Order.Game==Craft.Gather;
                var stock=entry.Value;
                for(int i=0;i<stock.Length;i++)
                {
                    bool picked=false;
                    if (active)
                        for(int k=0;k<t.Done;k++)
                            if (((int)t.Order.Id+k*7+k/4)%5==i) picked=true;
                    bool lifting=active && picked && t.LastPart==i && t.Elapsed-t.SuccessAt < .2;
                    stock[i].gameObject.SetActive((active || entry.Key!=WorkSite.Field) && (!picked || lifting || t?.Next==i));
                    if (entry.Key==WorkSite.Berry)
                    {
                        float f=lifting ? (float)(t.Elapsed-t.SuccessAt)*5:0;
                        stock[i].localPosition=berryPoints[i]+new Vector3(-.11f*f,.23f*f,-.26f*f);
                    }
                }
            }
        }
    }
}
