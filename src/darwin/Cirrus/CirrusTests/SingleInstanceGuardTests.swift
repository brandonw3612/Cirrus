import Foundation
import Testing
@testable import Cirrus

@MainActor
struct SingleInstanceGuardTests {
    @Test func allowsLaunchWhenNoOtherInstancesExist() {
        let current = RunningAppInstance(
            processIdentifier: 200,
            launchDate: Date(timeIntervalSince1970: 1_000),
            isFinishedLaunching: false
        )

        let primary = SingleInstanceGuard.primaryExistingInstance(
            current: current,
            candidates: [current]
        )

        #expect(primary == nil)
    }

    @Test func ignoresTerminatedInstances() {
        let current = RunningAppInstance(
            processIdentifier: 200,
            launchDate: Date(timeIntervalSince1970: 1_000),
            isFinishedLaunching: false
        )
        let terminated = RunningAppInstance(
            processIdentifier: 100,
            launchDate: Date(timeIntervalSince1970: 500),
            isFinishedLaunching: true,
            isTerminated: true
        )

        let primary = SingleInstanceGuard.primaryExistingInstance(
            current: current,
            candidates: [terminated, current]
        )

        #expect(primary == nil)
    }

    @Test func defersToAlreadyRunningInstance() {
        let existing = RunningAppInstance(
            processIdentifier: 100,
            launchDate: Date(timeIntervalSince1970: 500),
            isFinishedLaunching: true
        )
        let current = RunningAppInstance(
            processIdentifier: 200,
            launchDate: Date(timeIntervalSince1970: 1_000),
            isFinishedLaunching: false
        )

        let primary = SingleInstanceGuard.primaryExistingInstance(
            current: current,
            candidates: [existing, current]
        )

        #expect(primary == existing)
    }

    @Test func resolvesSimultaneousLaunchesDeterministically() {
        let sameDate = Date(timeIntervalSince1970: 1_000)
        let first = RunningAppInstance(
            processIdentifier: 100,
            launchDate: sameDate,
            isFinishedLaunching: false
        )
        let second = RunningAppInstance(
            processIdentifier: 101,
            launchDate: sameDate,
            isFinishedLaunching: false
        )

        #expect(SingleInstanceGuard.primaryExistingInstance(current: first, candidates: [first, second]) == nil)
        #expect(SingleInstanceGuard.primaryExistingInstance(current: second, candidates: [first, second]) == first)
    }

    @Test func skipsEnforcementInPreviewsAndTestsOnly() {
        #expect(SingleInstanceGuard.shouldSkipEnforcement(environment: ["XCODE_RUNNING_FOR_PREVIEWS": "1"]))
        #expect(SingleInstanceGuard.shouldSkipEnforcement(environment: ["XCTestConfigurationFilePath": "/tmp/test.xctestconfiguration"]))
        #expect(!SingleInstanceGuard.shouldSkipEnforcement(environment: [:]))
    }
}
