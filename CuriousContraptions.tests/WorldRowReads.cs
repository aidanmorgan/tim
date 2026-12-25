using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions.Tests;

/// <summary>Reads one row of a world of which a test holds only the bytes. The engine reads many rows of one world and passes its layout
/// to each reader; a test reads one, so its layout comes from the bytes here.</summary>
internal static class WorldRowReads
{
    extension(PhysicsGpuAbi)
    {
        public static ContactTriggerRead ReadTrigger(ReadOnlySpan<byte> world, int slot) =>
            PhysicsGpuAbi.ReadTrigger(world, PhysicsGpuAbi.Layout(world), slot);
        public static OrientationSensorRead ReadOrientationSensor(ReadOnlySpan<byte> world, int slot) =>
            PhysicsGpuAbi.ReadOrientationSensor(world, PhysicsGpuAbi.Layout(world), slot);
        public static PrismaticConstraintDeclaration ReadPrismatic(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadPrismatic(world, PhysicsGpuAbi.Layout(world), index);
        public static PrismaticDriveDeclaration? ReadPrismaticDrive(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadPrismaticDrive(world, PhysicsGpuAbi.Layout(world), index);
        public static bool ReadPrismaticMovingContact(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadPrismaticMovingContact(world, PhysicsGpuAbi.Layout(world), index);
        public static PrismaticMotorRead ReadPrismaticMotor(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadPrismaticMotor(world, PhysicsGpuAbi.Layout(world), index);
        public static RevoluteConstraintDeclaration ReadRevolute(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadRevolute(world, PhysicsGpuAbi.Layout(world), index);
        public static RevoluteDriveDeclaration? ReadRevoluteDrive(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadRevoluteDrive(world, PhysicsGpuAbi.Layout(world), index);
        public static RevoluteStateRead ReadRevoluteState(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadRevoluteState(world, PhysicsGpuAbi.Layout(world), index);
        public static CompliantSurfaceDeclaration ReadCompliantSurface(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadCompliantSurface(world, PhysicsGpuAbi.Layout(world), index);
        public static CompliantSurfaceRead ReadCompliantSurfaceDeflection(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadCompliantSurfaceDeflection(world, PhysicsGpuAbi.Layout(world), index);
        public static CompliantSampleRead ReadCompliantSample(ReadOnlySpan<byte> world, int surface, int dynamicIndex, int sample) =>
            PhysicsGpuAbi.ReadCompliantSample(world, PhysicsGpuAbi.Layout(world), surface, dynamicIndex, sample);
        public static MechanicalTransmissionDeclaration ReadMechanicalTransmission(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadMechanicalTransmission(world, PhysicsGpuAbi.Layout(world), index);
        public static MechanicalTransmissionStateRead ReadMechanicalTransmissionState(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadMechanicalTransmissionState(world, PhysicsGpuAbi.Layout(world), index);
        public static TensileSpanDeclaration ReadTensileSpan(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadTensileSpan(world, PhysicsGpuAbi.Layout(world), index);
        public static ContactLoadSensorDeclaration ReadContactLoadDeclaration(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadContactLoadDeclaration(world, PhysicsGpuAbi.Layout(world), index);
        public static ContactLoadSensorRead ReadContactLoadSensor(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadContactLoadSensor(world, PhysicsGpuAbi.Layout(world), index);
        public static ChamberRegionDeclaration ReadChamberDeclaration(ReadOnlySpan<byte> world, int index) =>
            PhysicsGpuAbi.ReadChamberDeclaration(world, PhysicsGpuAbi.Layout(world), index);
    }
}
