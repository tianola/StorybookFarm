#nullable enable
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

public sealed class VehicleService
{
    private readonly object gate = new();
    private readonly Dictionary<string, Vehicle> vehicles = new();
    private int nextId = 1;

    public Vehicle SpawnVehicle(string ownerId, VehicleType type, float x, float z)
    {
        lock (gate)
        {
            var vehicle = new Vehicle
            {
                Id = $"veh_{nextId++}",
                OwnerId = ownerId,
                Type = type,
                X = x,
                Z = z,
                Fuel = 100f,
                Health = 100f
            };
            vehicles[vehicle.Id] = vehicle;
            return vehicle;
        }
    }

    public Vehicle? GetVehicle(string vehicleId)
    {
        lock (gate) return vehicles.GetValueOrDefault(vehicleId);
    }

    public List<Vehicle> GetPlayerVehicles(string ownerId)
    {
        lock (gate) return vehicles.Values.Where(v => v.OwnerId == ownerId).ToList();
    }
}

public enum VehicleType
{
    Bicycle,
    Scooter,
    Car,
    Truck,
    SUV
}

public sealed class Vehicle
{
    public string Id { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public VehicleType Type { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public float Yaw { get; set; }
    public float Fuel { get; set; }
    public float Health { get; set; }
    public float Speed { get; set; }
}
