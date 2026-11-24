namespace Erp.Api.Services;

/// <summary>Erreur fonctionnelle renvoyée au client en HTTP 400 avec un message lisible.</summary>
public class ErreurMetier(string message) : Exception(message);
