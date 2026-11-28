using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class CoopPackMotionTests
{
    [UnityTest]
    public IEnumerator ThrownPackInterpolatesOnGuestAndKeepsItsLandingPose()
    {
        const ulong host = 11, guest = 22;
        var packObject = new GameObject("Thrown pack on guest");
        CoopShopCards room = null;
        try
        {
            var pack = packObject.AddComponent<WorldBoosterPack>();
            pack.Initialize(null, preRolledContents: CardCatalog.All.Take(CardDimensions.CardsPerBoosterPack).ToArray());
            CoopCardMessage request = default;
            room = new CoopShopCards(guest, host, new[] { host, guest }, (_, m) => request = m, _ => packObject.transform);
            room.Receive(host, new CoopCardMessage { Action = CoopCardAction.Progress });
            Assert.That(room.PickupPack(pack), Is.True);
            var launch = new CoopCardMessage { Action = CoopCardAction.Flight, Revision = 1, Card = request.Card,
                Position = Vector3.up, Rotation = Quaternion.identity };
            room.Receive(host, launch);
            var sample = launch;
            sample.Action = CoopCardAction.Motion;
            sample.Request = 2;
            sample.Position = new Vector3(.3f, 1.2f, 0f);
            sample.Rotation = Quaternion.Euler(25f, 40f, 35f);
            room.Receive(host, sample);
            float receivedAt = Time.unscaledTime;
            Assert.That(Vector3.Distance(pack.transform.position, launch.Position), Is.LessThan(.001f));

            var older = sample;
            older.Request = 1;
            older.Position = Vector3.left;
            room.Receive(host, older);
            float fraction;
            do
            {
                yield return null;
                room.Tick();
                fraction = Mathf.Clamp01((Time.unscaledTime - receivedAt) * 15f);
                var expected = Vector3.Lerp(launch.Position, sample.Position, fraction);
                Assert.That(Vector3.Distance(pack.transform.position, expected), Is.LessThan(.001f));
                Assert.That(Quaternion.Angle(pack.transform.rotation,
                    Quaternion.Slerp(launch.Rotation, sample.Rotation, fraction)), Is.LessThan(.1f));
            } while (fraction < 1f);

            var landing = launch;
            landing.Action = CoopCardAction.Ground;
            landing.Revision = 2;
            landing.Position = new Vector3(.7f, .1f, 0f);
            landing.Rotation = Quaternion.Euler(0f, 83f, 14f);
            room.Receive(host, landing);
            room.Receive(host, sample);
            room.Tick();
            Assert.That(Vector3.Distance(pack.transform.position, landing.Position), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(pack.transform.rotation, landing.Rotation), Is.LessThan(.1f));
        }
        finally
        {
            room?.Dispose();
            Object.DestroyImmediate(packObject);
        }
    }
}
