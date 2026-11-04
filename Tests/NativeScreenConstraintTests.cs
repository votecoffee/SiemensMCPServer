using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SiemensMCPServer.Tests
{
    public sealed class NativeScreenConstraintTests
    {
        private const string Animation = "<Hmi.Dynamic.VisibilityAnimation ID='20' CompositionName='Animations'><AttributeList><Visible>true</Visible><LowerLimit>1</LowerLimit><UpperLimit>3</UpperLimit></AttributeList><LinkList><Tag TargetID='@OpenLink'><Name>ExampleVisibility[3]</Name></Tag></LinkList></Hmi.Dynamic.VisibilityAnimation>";
        private static byte[] Screen(bool groupOwned, string version = "V15.1") => Encoding.UTF8.GetBytes("<Document><Engineering version='" + version + "'/><Hmi.Screen.Screen ID='0'><ObjectList><Hmi.Screen.Group ID='1' CompositionName='ScreenItems'><AttributeList><ObjectName>ExampleGroup</ObjectName></AttributeList><ObjectList>"
            + (groupOwned ? Animation : "<Hmi.Screen.GraphicView ID='2' CompositionName='ScreenItems'><AttributeList><ObjectName>ExampleGraphic</ObjectName></AttributeList><ObjectList>" + Animation + "</ObjectList></Hmi.Screen.GraphicView>") + "</ObjectList></Hmi.Screen.Group></ObjectList></Hmi.Screen.Screen></Document>");
        [Fact] public void V151RejectsGroupVisibilityBeforeNativeDispatchWithoutChangingBytes() {
            byte[] input = Screen(true), before = input.ToArray();
            var report = NativeXmlValidation.Analyze(input, "V15.1", screenConstraints: true);
            Assert.False(report.CanPublish); Assert.Contains(report.Checks, c => c.Id == "screen.animation.group-visibility" && c.Status == "failed");
            Assert.Throws<InvalidDataException>(() => report.RequirePassed()); Assert.Equal(Encoding.UTF8.GetString(input), NativeXmlValidation.Read(input)); Assert.Equal(before, input);
        }
        [Fact] public void ChildGraphicVisibilityKeepsTheExactTagRangeAndVisibleValue() {
            byte[] input = Screen(false), before = input.ToArray(); var report = NativeXmlValidation.Analyze(input, "V15.1", screenConstraints: true);
            Assert.True(report.CanPublish); Assert.Contains(report.Checks, c => c.Id == "screen.animation.group-visibility" && c.Status == "passed"); Assert.Equal(before, input);
        }
        [Fact] public void UnknownVersionsDoNotClaimAnimationSupportAndSelectedNativeVersionControlsTheRule() {
            var report = NativeXmlValidation.Analyze(Screen(true, "V19"), "V19", screenConstraints: true);
            Assert.Contains(report.Checks, c => c.Id == "screen.animation.group-visibility" && c.Status == "not-run");
            Assert.False(NativeXmlValidation.Analyze(Screen(true, "V19"), "V15.1", screenConstraints: true).CanPublish);
        }
        [Fact] public void DuplicateIdsAndSameCompositionNamesAreRejectedWithoutFlatteningNestedScopes() {
            string valid = Encoding.UTF8.GetString(Screen(false));
            Assert.False(NativeXmlValidation.Analyze(Encoding.UTF8.GetBytes(valid.Replace("ID='20'", "ID='2'")), "V15.1", screenConstraints: true).CanPublish);
            string extra = "<Hmi.Screen.GraphicView ID='3' CompositionName='ScreenItems'><AttributeList><ObjectName>ExampleGraphic</ObjectName></AttributeList></Hmi.Screen.GraphicView>";
            string duplicate = valid.Replace("</Hmi.Screen.GraphicView>", "</Hmi.Screen.GraphicView>" + extra);
            Assert.Contains(NativeXmlValidation.Analyze(Encoding.UTF8.GetBytes(duplicate), "V15.1", screenConstraints: true).Checks, c => c.Id == "screen.unique-object-names" && c.Status == "failed");
            // A group and its child are different ScreenItems compositions.
            Assert.True(NativeXmlValidation.Analyze(Encoding.UTF8.GetBytes(valid.Replace("ExampleGroup", "ExampleGraphic")), "V15.1", screenConstraints: true).CanPublish);
        }
        private sealed class EngineeringObjectDisposedException : Exception { }
        [Fact] public void WrappedDisposedNativeHandlesInvalidateOnceAndPreserveTheOriginalFailure() {
            var failure = new TargetInvocationException(new EngineeringObjectDisposedException()); int calls = 0, invalidations = 0;
            var actual = Assert.Throws<TargetInvocationException>(() => NativeHandleFailure.Run<object>(() => { calls++; throw failure; }, error => { invalidations++; throw new IOException("detach failed"); }));
            Assert.Same(failure, actual); Assert.Equal(1, calls); Assert.Equal(1, invalidations); Assert.True(actual.Data.Contains("attachmentInvalidationCleanupError"));
            Assert.False(NativeHandleFailure.InvalidatesAttachment(new ObjectDisposedException("local-file")));
            Assert.True(NativeHandleFailure.InvalidatesAttachment(new AggregateException(new IOException(), failure)));
        }
    }
}
