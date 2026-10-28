using System.Linq;
using NUnit.Framework;
using TramaRoads.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TramaRoads.Tests
{
    public sealed class RoadWorldStreamingEditModeTests
    {
        [Test]
        public void ManifestRejectsInvalidAndDuplicateChunkData()
        {
            var manifest=ScriptableObject.CreateInstance<RoadBakeManifest>();
            try
            {
                Assert.That(manifest.TryValidate(out _),Is.False);
                manifest.networkId="network";
                var first=new RoadChunkDefinition{id="a",scenePath="Assets/a.unity",bounds=new Bounds(Vector3.zero,Vector3.one)};
                manifest.chunks.Add(first);Assert.That(manifest.TryValidate(out var error),Is.True,error);
                var second=new RoadChunkDefinition{id="a",scenePath="Assets/b.unity",bounds=new Bounds(Vector3.zero,Vector3.one)};
                manifest.chunks.Add(second);Assert.That(manifest.TryValidate(out _),Is.False);
                second.id="b";second.scenePath=first.scenePath;Assert.That(manifest.TryValidate(out _),Is.False);
                second.scenePath="Assets/b.unity";second.bounds=new Bounds(new Vector3(float.NaN,0,0),Vector3.one);
                Assert.That(manifest.TryValidate(out _),Is.False);
            }
            finally { Object.DestroyImmediate(manifest); }
        }

        [Test]
        public void StreamerRejectsScaledWorldAnchorBeforeLoading()
        {
            var manifest=ScriptableObject.CreateInstance<RoadBakeManifest>();
            var parent=new GameObject("Scaled anchor");var host=new GameObject("Streamer");
            try
            {
                manifest.networkId="network";parent.transform.localScale=new Vector3(2,1,1);host.transform.SetParent(parent.transform,false);
                var streamer=host.AddComponent<RoadWorldStreamer>();streamer.manifest=manifest;streamer.target=host.transform;
                typeof(RoadWorldStreamer).GetMethod("Start",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(streamer,null);
                Assert.That(streamer.enabled,Is.False);Assert.That(streamer.LastError,Does.Contain("unit world scale"));Assert.That(streamer.LaneGraph,Is.Null);
            }
            finally { Object.DestroyImmediate(parent);Object.DestroyImmediate(manifest); }
        }

        [Test]
        public void BakeRejectsUntitledSceneWithoutChangingItOrCreatingOutput()
        {
            if(!Enumerable.Range(0,SceneManager.sceneCount).Any(i=>string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path)))
                Assert.Ignore("This test requires an already open untitled scene; it never changes the user's scenes.");
            string name="RoadBakeTest_"+System.Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets",name);
            string folder="Assets/"+name;
            var host=new GameObject("Bake preflight test");
            try
            {
                var network=host.AddComponent<RoadNetwork>();
                int sceneCount=SceneManager.sceneCount;
                Assert.That(RoadWorldBakeUtility.TryBake(network,folder,new RoadBakeSettings(),out var manifest,out var error),Is.False);
                Assert.That(manifest,Is.Null);
                Assert.That(error,Does.Contain("untitled"));
                Assert.That(SceneManager.sceneCount,Is.EqualTo(sceneCount));
                Assert.That(AssetDatabase.FindAssets("",new[]{folder}),Is.Empty);
            }
            finally { Object.DestroyImmediate(host);AssetDatabase.DeleteAsset(folder); }
        }

        [Test]
        public void BakeRejectsScaledNetworkBeforeCreatingOutput()
        {
            var host=new GameObject("Scaled bake preflight");
            try
            {
                var network=host.AddComponent<RoadNetwork>();host.transform.localScale=new Vector3(2,1,1);
                Assert.That(RoadWorldBakeUtility.TryBake(network,"Assets",new RoadBakeSettings(),out var manifest,out var error),Is.False);
                Assert.That(manifest,Is.Null);Assert.That(error,Does.Contain("unit world scale"));
                Assert.That(host.transform.localScale,Is.EqualTo(new Vector3(2,1,1)));
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}
